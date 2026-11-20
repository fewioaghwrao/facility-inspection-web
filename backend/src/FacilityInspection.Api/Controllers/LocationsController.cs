using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Locations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>設置場所マスタ（WEB-ADM-009）。</summary>
[ApiController]
[Route("api/v1/locations")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class LocationsController(LocationService service) : ControllerBase
{
    /// <summary>一覧。sort: code（既定。工場コード→場所コード）/ name / updatedDesc</summary>
    [HttpGet]
    public Task<PagedResult<LocationDto>> Search([FromQuery] LocationQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<LocationDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<LocationDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<LocationDto>> Create(CreateLocationRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public Task<LocationDto> Update(Guid id, UpdateLocationRequest request, CancellationToken ct)
        => service.UpdateAsync(id, request, ct);

    [HttpPatch("{id:guid}/active")]
    public Task<LocationDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct)
        => service.SetActiveAsync(id, request, ct);
}
