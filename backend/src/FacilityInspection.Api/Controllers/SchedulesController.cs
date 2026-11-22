using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Schedules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FacilityInspection.Api.Controllers;

/// <summary>
/// 点検予定（詳細設計書 7.2）。参照は Manager（全件）と Inspector（自分の予定のみ）、変更は Manager のみ。
/// 点検の開始・再開は POST /schedules/{id}/start（担当の Inspector 本人のみ）。
/// </summary>
[ApiController]
[Route("api/v1/schedules")]
[Authorize]
[Produces("application/json")]
public sealed class SchedulesController(ScheduleService service, InspectionService inspections) : ControllerBase
{
    /// <summary>
    /// 予定一覧。from/to（YYYY-MM-DD）・factorySiteId・equipmentId・assignedOperatorId（Manager のみ）・status・includeCancelled。
    /// sort: dateAsc（既定）/ dateDesc / equipment / operator
    /// </summary>
    [HttpGet]
    public Task<PagedResult<ScheduleDto>> Search([FromQuery] ScheduleQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);

    /// <summary>日別件数（月カレンダー用、最大62日、取消済みは除外）。</summary>
    [HttpGet("calendar")]
    public Task<IReadOnlyList<ScheduleCalendarDay>> Calendar([FromQuery] ScheduleCalendarQuery query, CancellationToken ct)
        => service.GetCalendarAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<ScheduleDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    /// <summary>予定作成。同時に未実施（NotStarted）の点検実績を作る。同設備・同日の有効予定があれば 409 schedule_duplicate。</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    [ProducesResponseType<ScheduleDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ScheduleDto>> Create(CreateScheduleRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>開始前の予定を変更（開始後は 409 schedule_locked）。</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<ScheduleDto> Update(Guid id, UpdateScheduleRequest request, CancellationToken ct)
        => service.UpdateAsync(id, request, ct);

    /// <summary>開始前の予定を取消（物理削除しない）。本文 { "reason": "..." } は任意。</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<ScheduleDto> Cancel(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelScheduleRequest? request, CancellationToken ct)
        => service.CancelAsync(id, request ?? new CancelScheduleRequest(null), ct);

    /// <summary>
    /// 点検の開始・再開（担当の Inspector 本人のみ）。NotStarted / Returned → InProgress。
    /// 初回は有効テンプレート項目の空の結果スナップショットを作る。実施中なら内容をそのまま返す。
    /// 本文 { "expectedRevision": n }（開始・差戻しからの再開では必須）。
    /// </summary>
    [HttpPost("{id:guid}/start")]
    [Authorize(Policy = AuthorizationPolicies.InspectorOnly)]
    public Task<InspectionDetailDto> Start(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] StartInspectionRequest? request,
        CancellationToken ct)
        => inspections.StartAsync(id, request ?? new StartInspectionRequest(null), ct);
}
