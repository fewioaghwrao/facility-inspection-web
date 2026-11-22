using FacilityInspection.Api.Security;
using FacilityInspection.Application.Operations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>運用情報（WEB-ADM-014）。バックアップの実行・復元は提供しない（サーバー管理者の作業）。</summary>
[ApiController]
[Route("api/v1/operations")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class OperationsController(BackupStatusService backups) : ControllerBase
{
    /// <summary>バックアップ状態（Ok / Stale / Failed / None）・最終成功日時・直近の実行履歴。</summary>
    [HttpGet("backups")]
    public Task<BackupStatusDto> Backups(CancellationToken ct) => backups.GetAsync(ct);
}
