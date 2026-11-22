using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Templates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FacilityInspection.Api.Controllers;

/// <summary>
/// 点検票テンプレート（WEB-ADM-010）。
/// 流れ：POST（v1ドラフト）→ PUT で編集 → POST publish（既定で有効化）。
/// 変更は POST versions で新版ドラフトを作り、同じ流れで公開する。公開済みの版は変更できない。
/// </summary>
[ApiController]
[Route("api/v1/templates")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class TemplatesController(TemplateService service) : ControllerBase
{
    /// <summary>一覧（版ごと）。sort: code（既定。コード→版の降順）/ name / updatedDesc</summary>
    [HttpGet]
    public Task<PagedResult<TemplateSummaryDto>> Search([FromQuery] TemplateQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<TemplateDetailDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    /// <summary>新しい系列を Version 1 の未公開ドラフトとして作成する。</summary>
    [HttpPost]
    [ProducesResponseType<TemplateDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TemplateDetailDto>> Create(CreateTemplateRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>未公開ドラフトの名称・項目を置き換える（公開済みは 409 template_locked）。</summary>
    [HttpPut("{id:guid}")]
    public Task<TemplateDetailDto> UpdateDraft(Guid id, UpdateTemplateDraftRequest request, CancellationToken ct)
        => service.UpdateDraftAsync(id, request, ct);

    /// <summary>未公開ドラフトを削除する。</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteDraft(Guid id, CancellationToken ct)
    {
        await service.DeleteDraftAsync(id, ct);
        return NoContent();
    }

    /// <summary>この版を元に新しい版のドラフトを作る（系列内の最大版 + 1）。</summary>
    [HttpPost("{id:guid}/versions")]
    [ProducesResponseType<TemplateDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TemplateDetailDto>> CreateNextVersion(Guid id, CancellationToken ct)
    {
        var created = await service.CreateNextVersionAsync(id, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>公開（以後は不変）。activate=true（既定）なら同系列の旧版を無効化してこの版を有効にする。</summary>
    [HttpPost("{id:guid}/publish")]
    public Task<TemplateDetailDto> Publish(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PublishTemplateRequest? request, CancellationToken ct)
        => service.PublishAsync(id, request ?? new PublishTemplateRequest(), ct);

    /// <summary>有効版の切替。</summary>
    [HttpPatch("{id:guid}/active")]
    public Task<TemplateDetailDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct)
        => service.SetActiveAsync(id, request, ct);
}
