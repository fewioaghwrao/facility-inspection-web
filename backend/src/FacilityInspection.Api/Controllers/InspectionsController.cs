using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using System.ComponentModel.DataAnnotations;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Photos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>
/// 点検実績（詳細設計書 6.3～6.7 / 7.2）。開始は POST /api/v1/schedules/{id}/start。
/// 更新系はすべて expectedRevision 必須で、古い Revision は 409 stale_revision。
/// </summary>
[ApiController]
[Route("api/v1/inspections")]
[Authorize]
[Produces("application/json")]
public sealed class InspectionsController(InspectionService commands, InspectionQueryService queries, PhotoService photos) : ControllerBase
{
    /// <summary>multipart 全体の上限。1枚の上限（Storage:MaxUploadBytes、既定10MB）はサービス側で検査する。</summary>
    private const long MaxPhotoRequestBytes = 32L * 1024 * 1024;

    /// <summary>
    /// 点検一覧（Manager：全件 / Inspector：自分の担当のみ）。status・from・to・factorySiteId・equipmentId・assignedOperatorId（Manager のみ）。
    /// 既定 pageSize=5。sort: dateDesc（既定）/ dateAsc / completedAsc / equipment
    /// </summary>
    [HttpGet]
    public Task<PagedResult<InspectionListItemDto>> Search([FromQuery] InspectionQuery query, CancellationToken ct)
        => queries.SearchAsync(query, ct);

    /// <summary>未実施一覧（実績なしの移行データも含む）。既定 sort=dateAsc。</summary>
    [HttpGet("not-started")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<PagedResult<InspectionListItemDto>> NotStarted([FromQuery] InspectionWorklistQuery query, CancellationToken ct)
        => queries.GetNotStartedAsync(query, ct);

    /// <summary>承認待ち一覧（Completed）。既定 sort=completedAsc。</summary>
    [HttpGet("approval-pending")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<PagedResult<InspectionListItemDto>> ApprovalPending([FromQuery] InspectionWorklistQuery query, CancellationToken ct)
        => queries.GetApprovalPendingAsync(query, ct);

    /// <summary>異常一覧（結果単位。完了済み以降の点検が対象）。sort: dateDesc（既定）/ dateAsc / equipment</summary>
    [HttpGet("abnormal")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<PagedResult<AbnormalResultDto>> Abnormal([FromQuery] InspectionWorklistQuery query, CancellationToken ct)
        => queries.GetAbnormalAsync(query, ct);

    /// <summary>点検詳細（結果・判定基準スナップショット・写真メタデータ）。担当外の Inspector は 404。</summary>
    [HttpGet("{id:guid}")]
    public Task<InspectionDetailDto> Get(Guid id, CancellationToken ct) => queries.GetDetailAsync(id, ct);

    /// <summary>下書き保存。全項目を送る。必須未入力は可、型の不一致・重複・欠落・余剰は 422。</summary>
    [HttpPut("{id:guid}/draft")]
    [Authorize(Policy = AuthorizationPolicies.InspectorOnly)]
    public Task<InspectionStateResponse> SaveDraft(Guid id, SaveDraftRequest request, CancellationToken ct)
        => commands.SaveDraftAsync(id, request, ct);

    /// <summary>開始の取消（誤って開始したとき）。未入力・写真なし・初回開始の場合だけ未実施に戻す。</summary>
    [HttpPost("{id:guid}/cancel-start")]
    [Authorize(Policy = AuthorizationPolicies.InspectorOnly)]
    public Task<InspectionStateResponse> CancelStart(Guid id, RevisionRequest request, CancellationToken ct)
        => commands.CancelStartAsync(id, request, ct);

    /// <summary>完了（Completed：承認待ち）。保存済みの結果で検証するため、先に下書き保存すること。</summary>
    [HttpPost("{id:guid}/complete")]
    [Authorize(Policy = AuthorizationPolicies.InspectorOnly)]
    public Task<InspectionStateResponse> Complete(Guid id, RevisionRequest request, CancellationToken ct)
        => commands.CompleteAsync(id, request, ct);

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<InspectionStateResponse> Approve(Guid id, RevisionRequest request, CancellationToken ct)
        => commands.ApproveAsync(id, request, ct);

    /// <summary>差戻し（理由 1～500文字）。担当者は再開して修正できる。</summary>
    [HttpPost("{id:guid}/return")]
    [Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
    public Task<InspectionStateResponse> Return(Guid id, ReturnInspectionRequest request, CancellationToken ct)
        => commands.ReturnAsync(id, request, ct);

    /// <summary>
    /// 項目別の写真登録（multipart/form-data：file・expectedRevision・caption・capturedAtUtc）。
    /// 割当本人・実施中のみ。JPEG / PNG / WebP を実体で判定し、点検の Revision を進める。
    /// </summary>
    [HttpPost("{id:guid}/results/{resultId:guid}/photos")]
    [Authorize(Policy = AuthorizationPolicies.InspectorOnly)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxPhotoRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxPhotoRequestBytes)]
    [ProducesResponseType<PhotoUploadedResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PhotoUploadedResponse>> UploadPhoto(Guid id, Guid resultId, [FromForm] PhotoUploadForm form, CancellationToken ct)
    {
        await using var stream = form.File!.OpenReadStream();
        var uploaded = await photos.UploadAsync(
            id,
            resultId,
            new PhotoUploadCommand(form.ExpectedRevision!.Value, stream, form.File.FileName, form.Caption, form.CapturedAtUtc),
            ct);
        return Created(uploaded.ContentUrl, uploaded);
    }
}

/// <summary>写真アップロードのフォーム。</summary>
public sealed class PhotoUploadForm
{
    [Required]
    public IFormFile? File { get; set; }

    [Required]
    public long? ExpectedRevision { get; set; }

    [StringLength(200)]
    public string? Caption { get; set; }

    public DateTimeOffset? CapturedAtUtc { get; set; }
}
