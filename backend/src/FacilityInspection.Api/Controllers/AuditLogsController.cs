using FacilityInspection.Api.Security;
using FacilityInspection.Application.AuditLogs;
using FacilityInspection.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>監査ログ検索（WEB-ADM-013）。読み取り専用。</summary>
[ApiController]
[Route("api/v1/audit-logs")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class AuditLogsController(AuditLogService service) : ControllerBase
{
    /// <summary>
    /// from・to（業務日 YYYY-MM-DD、両端を含む）・operatorId・actionType・entityType・entityId・succeeded。
    /// 既定 pageSize=10、sort: occurredDesc（既定）/ occurredAsc
    /// </summary>
    [HttpGet]
    public Task<PagedResult<AuditLogDto>> Search([FromQuery] AuditLogQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);
}
