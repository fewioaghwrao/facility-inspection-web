using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.FactorySites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>工場マスタ（WEB-ADM-009）。</summary>
[ApiController]
[Route("api/v1/factory-sites")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class FactorySitesController(FactorySiteService service) : ControllerBase
{
    /// <summary>一覧。sort: code（既定）/ name / updatedDesc</summary>
    [HttpGet]
    public Task<PagedResult<FactorySiteDto>> Search([FromQuery] FactorySiteQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<FactorySiteDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<FactorySiteDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<FactorySiteDto>> Create(CreateFactorySiteRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public Task<FactorySiteDto> Update(Guid id, UpdateFactorySiteRequest request, CancellationToken ct)
        => service.UpdateAsync(id, request, ct);

    /// <summary>有効・無効の切替（物理削除はしない）。</summary>
    [HttpPatch("{id:guid}/active")]
    public Task<FactorySiteDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct)
        => service.SetActiveAsync(id, request, ct);
}
