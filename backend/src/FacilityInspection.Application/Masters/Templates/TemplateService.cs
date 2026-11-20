using System.Linq.Expressions;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.InspectionTemplates;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Masters.Templates;

/// <summary>
/// 点検票テンプレート。系列（TemplateCode）×版（Version）で管理し、公開後は不変。
/// 変更は新版ドラフトを作成 → 編集 → 公開（必要なら有効化）の順で行う（詳細設計書 6.8）。
/// </summary>
public sealed class TemplateService(IAppDbContext db, IClock clock, ICurrentUser currentUser, IAuditWriter audit)
{
    private static readonly Dictionary<string, Func<IQueryable<InspectionTemplate>, IOrderedQueryable<InspectionTemplate>>> Sorts = new()
    {
        ["code"] = q => q.OrderBy(x => x.TemplateCode).ThenByDescending(x => x.Version),
        ["name"] = q => q.OrderBy(x => x.Name).ThenBy(x => x.TemplateCode).ThenByDescending(x => x.Version),
        ["updatedDesc"] = q => q.OrderByDescending(x => x.UpdatedAtUtc ?? x.CreatedAtUtc).ThenBy(x => x.TemplateCode),
    };

    private static readonly Expression<Func<InspectionTemplate, TemplateSummaryDto>> ToSummary = x => new TemplateSummaryDto(
        x.Id,
        x.TemplateCode,
        x.Name,
        x.EquipmentType,
        x.Version,
        x.IsActive,
        x.PublishedAtUtc != null,
        x.PublishedAtUtc,
        x.Items.Count,
        x.CreatedAtUtc,
        x.UpdatedAtUtc);

    public async Task<PagedResult<TemplateSummaryDto>> SearchAsync(TemplateQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(Sorts.Keys.ToHashSet(), "code");

        var q = db.InspectionTemplates.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.TemplateCode))
        {
            var code = Text.NormalizeCode(query.TemplateCode);
            q = q.Where(x => x.TemplateCode == code);
        }

        if (query.EquipmentType is { } type)
        {
            q = q.Where(x => x.EquipmentType == type);
        }

        if (query.ActiveOnly)
        {
            q = q.Where(x => x.IsActive);
        }

        if (query.LatestOnly)
        {
            q = q.Where(x => x.Version == db.InspectionTemplates.Where(y => y.TemplateCode == x.TemplateCode).Max(y => y.Version));
        }

        if (Text.Keyword(query.Q) is { } kw)
        {
            var upper = kw.ToUpperInvariant();
            q = q.Where(x => x.TemplateCode.Contains(upper) || x.Name.Contains(kw));
        }

        return await q.ApplySort(page.Sort!, Sorts).Select(ToSummary).ToPagedResultAsync(page, ct);
    }

    public async Task<TemplateDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var template = await db.InspectionTemplates.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("テンプレート");
        return ToDetail(template);
    }

    public async Task<TemplateDetailDto> CreateAsync(CreateTemplateRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var code = Text.NormalizeCode(request.TemplateCode);
        if (await db.InspectionTemplates.AnyAsync(x => x.TemplateCode == code, ct))
        {
            throw new ConflictException(
                MasterErrorCodes.TemplateCodeExists,
                $"テンプレートコード {code} は既に存在します。変更する場合は新しいバージョンを作成してください。");
        }

        var now = clock.UtcNow;
        var template = new InspectionTemplate(Guid.CreateVersion7(), request.TemplateCode, request.Name, request.EquipmentType, 1, now);
        template.ReplaceItems(ToDefinitions(request.Items), Guid.CreateVersion7, now);

        db.InspectionTemplates.Add(template);
        audit.Add(AuditActionType.Create, AuditEntityType.InspectionTemplate, template.Id, after: Snapshot(template));
        await db.SaveChangesAsync(ct);
        return ToDetail(template);
    }

    public async Task<TemplateDetailDto> UpdateDraftAsync(Guid id, UpdateTemplateDraftRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var template = await FindWithItemsAsync(id, ct);
        var before = Snapshot(template);
        var now = clock.UtcNow;

        template.Rename(request.Name, now);
        foreach (var removed in template.ReplaceItems(ToDefinitions(request.Items), Guid.CreateVersion7, now))
        {
            db.RemoveEntity(removed);
        }

        audit.Add(AuditActionType.Update, AuditEntityType.InspectionTemplate, template.Id, before, Snapshot(template));
        await db.SaveChangesAsync(ct);
        return ToDetail(template);
    }

    /// <summary>未公開ドラフトのみ削除できる（公開済みは履歴として残す）。</summary>
    public async Task DeleteDraftAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var template = await FindWithItemsAsync(id, ct);
        if (template.PublishedAtUtc is not null)
        {
            throw new ConflictException(Domain.Common.DomainErrorCodes.TemplateLocked, "公開済みのテンプレートは削除できません。無効化してください。");
        }

        var before = Snapshot(template);
        foreach (var item in template.Items.ToList())
        {
            db.RemoveEntity(item);
        }

        db.RemoveEntity(template);
        audit.Add(AuditActionType.Delete, AuditEntityType.InspectionTemplate, template.Id, before);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>既存版を元に、系列内の最大版 + 1 のドラフトを作る（POST /templates/{id}/versions）。</summary>
    public async Task<TemplateDetailDto> CreateNextVersionAsync(Guid sourceId, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var source = await db.InspectionTemplates.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == sourceId, ct)
            ?? throw new NotFoundException("テンプレート");

        var draft = await db.InspectionTemplates.AsNoTracking()
            .Where(x => x.TemplateCode == source.TemplateCode && x.PublishedAtUtc == null)
            .Select(x => new { x.Id, x.Version })
            .FirstOrDefaultAsync(ct);
        if (draft is not null)
        {
            throw new ConflictException(
                MasterErrorCodes.TemplateDraftExists,
                $"未公開のドラフト（Version {draft.Version}, Id {draft.Id}）が既にあります。そちらを編集してください。");
        }

        var maxVersion = await db.InspectionTemplates.Where(x => x.TemplateCode == source.TemplateCode).MaxAsync(x => x.Version, ct);
        var next = source.CreateNextVersion(Guid.CreateVersion7(), maxVersion + 1, Guid.CreateVersion7, clock.UtcNow);

        db.InspectionTemplates.Add(next);
        audit.Add(AuditActionType.Create, AuditEntityType.InspectionTemplate, next.Id, after: Snapshot(next), reason: $"copied from {source.Id}");
        await db.SaveChangesAsync(ct);
        return ToDetail(next);
    }

    public async Task<TemplateDetailDto> PublishAsync(Guid id, PublishTemplateRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        await using var tx = await db.BeginTransactionAsync(ct);
        var template = await FindWithItemsAsync(id, ct);
        var before = Snapshot(template);

        template.Publish(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        if (request.Activate)
        {
            await ActivateCoreAsync(template, ct);
        }

        audit.Add(AuditActionType.Update, AuditEntityType.InspectionTemplate, template.Id, before, Snapshot(template), reason: "publish");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDetail(template);
    }

    /// <summary>有効版の切替（PATCH /templates/{id}/active）。有効化すると同系列の他の版は無効化される。</summary>
    public async Task<TemplateDetailDto> SetActiveAsync(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        await using var tx = await db.BeginTransactionAsync(ct);
        var template = await FindWithItemsAsync(id, ct);
        if (template.IsActive == request.IsActive)
        {
            return ToDetail(template);
        }

        var before = Snapshot(template);
        if (request.IsActive)
        {
            await ActivateCoreAsync(template, ct);
        }
        else
        {
            template.Deactivate(clock.UtcNow);
        }

        audit.Add(AuditActionType.Update, AuditEntityType.InspectionTemplate, template.Id, before, Snapshot(template));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDetail(template);
    }

    /// <summary>
    /// 旧有効版を無効化して保存してから対象を有効化する。部分UNIQUE (template_code WHERE is_active) に
    /// 更新順で引っかからないよう、2回に分けて保存する（呼び出し側のトランザクション内で実行）。
    /// </summary>
    private async Task ActivateCoreAsync(InspectionTemplate template, CancellationToken ct)
    {
        if (template.PublishedAtUtc is null)
        {
            throw new Domain.Common.DomainException(Domain.Common.DomainErrorCodes.ValidationFailed, "公開前のテンプレートは有効化できません。");
        }

        var now = clock.UtcNow;
        var others = await db.InspectionTemplates
            .Where(x => x.TemplateCode == template.TemplateCode && x.IsActive && x.Id != template.Id)
            .ToListAsync(ct);
        foreach (var other in others)
        {
            other.Deactivate(now);
            audit.Add(AuditActionType.Update, AuditEntityType.InspectionTemplate, other.Id,
                new { other.Version, IsActive = true }, new { other.Version, IsActive = false }, reason: $"superseded by {template.Id}");
        }

        await db.SaveChangesAsync(ct);
        template.Activate(now);
    }

    private async Task<InspectionTemplate> FindWithItemsAsync(Guid id, CancellationToken ct)
        => await db.InspectionTemplates.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("テンプレート");

    private static List<ItemDefinition> ToDefinitions(IReadOnlyList<TemplateItemInput>? items)
        => (items ?? []).Select(i => i.ToDefinition()).ToList();

    private static TemplateDetailDto ToDetail(InspectionTemplate t) => new(
        t.Id,
        t.TemplateCode,
        t.Name,
        t.EquipmentType,
        t.Version,
        t.IsActive,
        t.IsPublished,
        t.PublishedAtUtc,
        t.Items.OrderBy(i => i.DisplayOrder).Select(i => new TemplateItemDto(
            i.Id, i.ItemName, i.InputType, i.Unit, i.MinimumValue, i.MaximumValue, i.DisplayOrder, i.IsRequired, i.IsActive, i.Description)).ToList(),
        t.CreatedAtUtc,
        t.UpdatedAtUtc);

    private static object Snapshot(InspectionTemplate t) => new
    {
        t.TemplateCode,
        t.Name,
        t.EquipmentType,
        t.Version,
        t.IsActive,
        t.PublishedAtUtc,
        Items = t.Items.OrderBy(i => i.DisplayOrder).Select(i => new
        {
            i.ItemName, i.InputType, i.Unit, i.MinimumValue, i.MaximumValue, i.DisplayOrder, i.IsRequired, i.IsActive,
        }),
    };
}
