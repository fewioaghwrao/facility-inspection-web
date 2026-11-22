using FacilityInspection.Api.Security;
using FacilityInspection.Application.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>管理者ダッシュボード（WEB-ADM-001 / DEC-09）。</summary>
[ApiController]
[Route("api/v1/dashboard")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class DashboardController(DashboardService service) : ControllerBase
{
    /// <summary>
    /// 当日の予定と状態別件数・進捗率、期限超過の未実施／実施中、承認待ち、差戻し中、直近の異常、日別推移、
    /// 承認待ちと異常の先頭5件。date（YYYY-MM-DD、既定は業務日の今日）・abnormalDays（既定30）・trendDays（既定7）。
    /// </summary>
    [HttpGet]
    public Task<DashboardDto> Get([FromQuery] DashboardQuery query, CancellationToken ct) => service.GetAsync(query, ct);
}
