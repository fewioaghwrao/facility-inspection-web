namespace FacilityInspection.Client.Api;

// frontend/lib/api/endpoints.ts に対応するエンドポイント群。

public sealed class AuthApi(ApiClient api)
{
    public Task<Me> MeAsync(CancellationToken ct = default) => api.GetAsync<Me>("/auth/me", ct: ct);

    public async Task<Me> LoginAsync(string loginId, string password, CancellationToken ct = default)
    {
        api.ResetCsrfToken();
        var me = await api.SendJsonAsync<Me>(HttpMethod.Post, "/auth/login", new { loginId, password }, ct: ct).ConfigureAwait(false);
        api.ResetCsrfToken(); // トークンはユーザーに紐づくので取り直す
        return me;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            await api.SendAsync<NoContent>(HttpMethod.Post, "/auth/logout", null, null, ct).ConfigureAwait(false);
        }
        finally
        {
            api.ResetCsrfToken();
        }
    }
}

public sealed record ScheduleSearch(
    Guid? AssignedOperatorId = null,
    Guid? EquipmentId = null,
    bool? IncludeCancelled = null,
    DateOnly? From = null,
    DateOnly? To = null,
    InspectionStatus? Status = null,
    int? Page = null,
    int? PageSize = null,
    string? Sort = null);

public sealed class ScheduleApi(ApiClient api)
{
    public Task<IReadOnlyList<ScheduleCalendarDay>> CalendarAsync(DateOnly from, DateOnly to, Guid? assignedOperatorId = null, CancellationToken ct = default)
        => api.GetAsync<IReadOnlyList<ScheduleCalendarDay>>("/schedules/calendar", new Query().Add("from", from).Add("to", to).Add("assignedOperatorId", assignedOperatorId), ct);

    public Task<Paged<Schedule>> SearchAsync(ScheduleSearch q, CancellationToken ct = default)
        => api.GetAsync<Paged<Schedule>>("/schedules", new Query()
            .Add("assignedOperatorId", q.AssignedOperatorId)
            .Add("equipmentId", q.EquipmentId)
            .Add("includeCancelled", q.IncludeCancelled)
            .Add("from", q.From)
            .Add("to", q.To)
            .Add("status", q.Status)
            .Add("page", q.Page)
            .Add("pageSize", q.PageSize)
            .Add("sort", q.Sort), ct);

    public Task<Schedule> CreateAsync(ScheduleInput input, CancellationToken ct = default)
        => api.SendJsonAsync<Schedule>(HttpMethod.Post, "/schedules", input, ct: ct);

    public Task<Schedule> UpdateAsync(Guid id, ScheduleInput input, CancellationToken ct = default)
        => api.SendJsonAsync<Schedule>(HttpMethod.Put, $"/schedules/{id}", input, ct: ct);

    public Task<Schedule> CancelAsync(Guid id, string? reason, CancellationToken ct = default)
        => api.SendJsonAsync<Schedule>(HttpMethod.Post, $"/schedules/{id}/cancel", new { reason }, ct: ct);

    /// <summary>開始・再開。返り値は点検詳細。</summary>
    public Task<InspectionDetail> StartAsync(Guid scheduleId, long? expectedRevision, CancellationToken ct = default)
        => api.SendJsonAsync<InspectionDetail>(HttpMethod.Post, $"/schedules/{scheduleId}/start", new { expectedRevision }, ct: ct);
}

public sealed record InspectionSearch(
    InspectionStatus? Status = null,
    Guid? FactorySiteId = null,
    Guid? EquipmentId = null,
    Guid? AssignedOperatorId = null,
    bool? IncludeCancelled = null,
    DateOnly? From = null,
    DateOnly? To = null,
    int? Page = null,
    int? PageSize = null,
    string? Sort = null);

public sealed record WorklistSearch(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? FactorySiteId = null,
    Guid? EquipmentId = null,
    int? Page = null,
    int? PageSize = null,
    string? Sort = null)
{
    internal Query ToQuery() => new Query()
        .Add("from", From)
        .Add("to", To)
        .Add("factorySiteId", FactorySiteId)
        .Add("equipmentId", EquipmentId)
        .Add("page", Page)
        .Add("pageSize", PageSize)
        .Add("sort", Sort);
}

public sealed class InspectionApi(ApiClient api)
{
    public Task<Paged<InspectionListItem>> SearchAsync(InspectionSearch q, CancellationToken ct = default)
        => api.GetAsync<Paged<InspectionListItem>>("/inspections", new Query()
            .Add("status", q.Status)
            .Add("factorySiteId", q.FactorySiteId)
            .Add("equipmentId", q.EquipmentId)
            .Add("assignedOperatorId", q.AssignedOperatorId)
            .Add("includeCancelled", q.IncludeCancelled)
            .Add("from", q.From)
            .Add("to", q.To)
            .Add("page", q.Page)
            .Add("pageSize", q.PageSize)
            .Add("sort", q.Sort), ct);

    public Task<InspectionDetail> GetAsync(Guid id, CancellationToken ct = default)
        => api.GetAsync<InspectionDetail>($"/inspections/{id}", ct: ct);

    public Task<InspectionState> SaveDraftAsync(Guid id, long expectedRevision, IReadOnlyList<DraftItem> items, CancellationToken ct = default)
        => api.SendJsonAsync<InspectionState>(HttpMethod.Put, $"/inspections/{id}/draft", new { expectedRevision, items }, ct: ct);

    public Task<InspectionState> CompleteAsync(Guid id, long expectedRevision, CancellationToken ct = default)
        => api.SendJsonAsync<InspectionState>(HttpMethod.Post, $"/inspections/{id}/complete", new { expectedRevision }, ct: ct);

    /// <summary>誤って開始した点検を未実施に戻す（未入力・写真なし・初回開始のみ）</summary>
    public Task<InspectionState> CancelStartAsync(Guid id, long expectedRevision, CancellationToken ct = default)
        => api.SendJsonAsync<InspectionState>(HttpMethod.Post, $"/inspections/{id}/cancel-start", new { expectedRevision }, ct: ct);

    public Task<InspectionState> ApproveAsync(Guid id, long expectedRevision, CancellationToken ct = default)
        => api.SendJsonAsync<InspectionState>(HttpMethod.Post, $"/inspections/{id}/approve", new { expectedRevision }, ct: ct);

    public Task<InspectionState> ReturnForCorrectionAsync(Guid id, long expectedRevision, string reason, CancellationToken ct = default)
        => api.SendJsonAsync<InspectionState>(HttpMethod.Post, $"/inspections/{id}/return", new { expectedRevision, reason }, ct: ct);

    public Task<Paged<InspectionListItem>> NotStartedAsync(WorklistSearch q, CancellationToken ct = default)
        => api.GetAsync<Paged<InspectionListItem>>("/inspections/not-started", q.ToQuery(), ct);

    public Task<Paged<InspectionListItem>> ApprovalPendingAsync(WorklistSearch q, CancellationToken ct = default)
        => api.GetAsync<Paged<InspectionListItem>>("/inspections/approval-pending", q.ToQuery(), ct);

    public Task<Paged<AbnormalResult>> AbnormalAsync(WorklistSearch q, CancellationToken ct = default)
        => api.GetAsync<Paged<AbnormalResult>>("/inspections/abnormal", q.ToQuery(), ct);
}

public sealed class PhotoApi(ApiClient api)
{
    /// <summary>1枚の上限（サーバー既定 Storage:MaxUploadBytes＝10MB）。超えるものは送らずに止める。</summary>
    public const long MaxUploadBytes = 10L * 1024 * 1024;

    public static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
    };

    public Task<PhotoUploaded> UploadAsync(
        Guid inspectionId, Guid resultId, byte[] content, string fileName, long expectedRevision, string? caption = null, DateTimeOffset? capturedAtUtc = null, CancellationToken ct = default)
    {
        var contentType = ContentTypes.TryGetValue(Path.GetExtension(fileName), out var t) ? t : "application/octet-stream";
        // 再送（CSRF の取り直し）に備えて、送るたびに本文を作り直す
        HttpContent Build()
        {
            var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            form.Add(file, "file", fileName);
            form.Add(new StringContent(expectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)), "expectedRevision");
            if (!string.IsNullOrWhiteSpace(caption))
            {
                form.Add(new StringContent(caption), "caption");
            }

            if (capturedAtUtc is { } at)
            {
                form.Add(new StringContent(at.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture)), "capturedAtUtc");
            }

            return form;
        }

        return api.SendAsync<PhotoUploaded>(HttpMethod.Post, $"/inspections/{inspectionId}/results/{resultId}/photos", null, Build, ct);
    }

    public Task<PhotoDeleted> RemoveAsync(Guid photoId, long expectedRevision, CancellationToken ct = default)
        => api.SendAsync<PhotoDeleted>(HttpMethod.Delete, $"/photos/{photoId}", new Query().Add("expectedRevision", expectedRevision), null, ct);

    public Task<byte[]> GetContentAsync(string contentUrl, CancellationToken ct = default) => api.GetBytesAsync(contentUrl, ct);
}

public sealed class DashboardApi(ApiClient api)
{
    public Task<Dashboard> GetAsync(DateOnly? date = null, CancellationToken ct = default)
        => api.GetAsync<Dashboard>("/dashboard", new Query().Add("date", date), ct);
}

public sealed record ListQuery(int? Page = null, int? PageSize = null, string? Sort = null, string? Q = null)
{
    internal Query ToQuery() => new Query().Add("page", Page).Add("pageSize", PageSize).Add("sort", Sort).Add("q", Q);
}

public sealed class SiteApi(ApiClient api)
{
    public Task<Paged<FactorySite>> SearchAsync(ListQuery q, bool? includeInactive = null, CancellationToken ct = default)
        => api.GetAsync<Paged<FactorySite>>("/factory-sites", q.ToQuery().Add("includeInactive", includeInactive), ct);

    public Task<FactorySite> CreateAsync(string code, string name, string? description, CancellationToken ct = default)
        => api.SendJsonAsync<FactorySite>(HttpMethod.Post, "/factory-sites", new { code, name, description }, ct: ct);

    public Task<FactorySite> UpdateAsync(Guid id, string name, string? description, CancellationToken ct = default)
        => api.SendJsonAsync<FactorySite>(HttpMethod.Put, $"/factory-sites/{id}", new { name, description }, ct: ct);

    public Task<FactorySite> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
        => api.SendJsonAsync<FactorySite>(HttpMethod.Patch, $"/factory-sites/{id}/active", new { isActive }, ct: ct);
}

public sealed class LocationApi(ApiClient api)
{
    public Task<Paged<Location>> SearchAsync(ListQuery q, Guid? factorySiteId = null, bool? includeInactive = null, CancellationToken ct = default)
        => api.GetAsync<Paged<Location>>("/locations", q.ToQuery().Add("factorySiteId", factorySiteId).Add("includeInactive", includeInactive), ct);

    public Task<Location> CreateAsync(Guid factorySiteId, string code, string name, string? floor, string? description, CancellationToken ct = default)
        => api.SendJsonAsync<Location>(HttpMethod.Post, "/locations", new { factorySiteId, code, name, floor, description }, ct: ct);

    public Task<Location> UpdateAsync(Guid id, string name, string? floor, string? description, CancellationToken ct = default)
        => api.SendJsonAsync<Location>(HttpMethod.Put, $"/locations/{id}", new { name, floor, description }, ct: ct);

    public Task<Location> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
        => api.SendJsonAsync<Location>(HttpMethod.Patch, $"/locations/{id}/active", new { isActive }, ct: ct);
}

public sealed class EquipmentApi(ApiClient api)
{
    public Task<Paged<Equipment>> SearchAsync(
        ListQuery q, Guid? factorySiteId = null, Guid? locationId = null, EquipmentType? equipmentType = null, EquipmentStatus? status = null, CancellationToken ct = default)
        => api.GetAsync<Paged<Equipment>>("/equipments", q.ToQuery()
            .Add("factorySiteId", factorySiteId)
            .Add("locationId", locationId)
            .Add("equipmentType", equipmentType)
            .Add("status", status), ct);

    public Task<Equipment> CreateAsync(EquipmentCreate input, CancellationToken ct = default)
        => api.SendJsonAsync<Equipment>(HttpMethod.Post, "/equipments", input, ct: ct);

    public Task<Equipment> UpdateAsync(Guid id, EquipmentUpdate input, CancellationToken ct = default)
        => api.SendJsonAsync<Equipment>(HttpMethod.Put, $"/equipments/{id}", input, ct: ct);
}

public sealed class TemplateApi(ApiClient api)
{
    public Task<Paged<TemplateSummary>> SearchAsync(
        ListQuery q, string? templateCode = null, EquipmentType? equipmentType = null, bool? activeOnly = null, bool? latestOnly = null, CancellationToken ct = default)
        => api.GetAsync<Paged<TemplateSummary>>("/templates", q.ToQuery()
            .Add("templateCode", templateCode)
            .Add("equipmentType", equipmentType)
            .Add("activeOnly", activeOnly)
            .Add("latestOnly", latestOnly), ct);

    public Task<TemplateDetail> GetAsync(Guid id, CancellationToken ct = default) => api.GetAsync<TemplateDetail>($"/templates/{id}", ct: ct);

    public Task<TemplateDetail> CreateAsync(string templateCode, string name, EquipmentType equipmentType, IReadOnlyList<TemplateItemInput> items, CancellationToken ct = default)
        => api.SendJsonAsync<TemplateDetail>(HttpMethod.Post, "/templates", new { templateCode, name, equipmentType, items }, ct: ct);

    public Task<TemplateDetail> UpdateDraftAsync(Guid id, string name, IReadOnlyList<TemplateItemInput> items, CancellationToken ct = default)
        => api.SendJsonAsync<TemplateDetail>(HttpMethod.Put, $"/templates/{id}", new { name, items }, ct: ct);

    public Task DeleteDraftAsync(Guid id, CancellationToken ct = default)
        => api.SendAsync<NoContent>(HttpMethod.Delete, $"/templates/{id}", null, null, ct);

    public Task<TemplateDetail> CreateNextVersionAsync(Guid id, CancellationToken ct = default)
        => api.SendAsync<TemplateDetail>(HttpMethod.Post, $"/templates/{id}/versions", null, null, ct);

    public Task<TemplateDetail> PublishAsync(Guid id, bool activate, CancellationToken ct = default)
        => api.SendJsonAsync<TemplateDetail>(HttpMethod.Post, $"/templates/{id}/publish", new { activate }, ct: ct);

    public Task<TemplateDetail> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
        => api.SendJsonAsync<TemplateDetail>(HttpMethod.Patch, $"/templates/{id}/active", new { isActive }, ct: ct);
}

public sealed class OperatorApi(ApiClient api)
{
    public Task<Paged<Operator>> SearchAsync(ListQuery q, Role? role = null, bool? includeInactive = null, CancellationToken ct = default)
        => api.GetAsync<Paged<Operator>>("/operators", q.ToQuery().Add("role", role).Add("includeInactive", includeInactive), ct);

    public Task<Operator> CreateAsync(string loginId, string displayName, Role role, string password, CancellationToken ct = default)
        => api.SendJsonAsync<Operator>(HttpMethod.Post, "/operators", new { loginId, displayName, role, password }, ct: ct);

    public Task<Operator> UpdateAsync(Guid id, string displayName, Role role, CancellationToken ct = default)
        => api.SendJsonAsync<Operator>(HttpMethod.Put, $"/operators/{id}", new { displayName, role }, ct: ct);

    public Task<Operator> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
        => api.SendJsonAsync<Operator>(HttpMethod.Patch, $"/operators/{id}/active", new { isActive }, ct: ct);

    public Task ResetPasswordAsync(Guid id, string newPassword, CancellationToken ct = default)
        => api.SendJsonAsync<NoContent>(HttpMethod.Post, $"/operators/{id}/password", new { newPassword }, ct: ct);
}

public sealed record AuditSearch(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? OperatorId = null,
    AuditActionType? ActionType = null,
    AuditEntityType? EntityType = null,
    Guid? EntityId = null,
    bool? Succeeded = null,
    int? Page = null,
    int? PageSize = null,
    string? Sort = null);

public sealed class AuditApi(ApiClient api)
{
    public Task<Paged<AuditLog>> SearchAsync(AuditSearch q, CancellationToken ct = default)
        => api.GetAsync<Paged<AuditLog>>("/audit-logs", new Query()
            .Add("from", q.From)
            .Add("to", q.To)
            .Add("operatorId", q.OperatorId)
            .Add("actionType", q.ActionType)
            .Add("entityType", q.EntityType)
            .Add("entityId", q.EntityId)
            .Add("succeeded", q.Succeeded)
            .Add("page", q.Page)
            .Add("pageSize", q.PageSize)
            .Add("sort", q.Sort), ct);
}
