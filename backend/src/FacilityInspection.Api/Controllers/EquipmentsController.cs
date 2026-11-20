using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Equipments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>設備台帳（WEB-ADM-009）。無効化は PUT の status（Suspended / Retired）で行う。</summary>
[ApiController]
[Route("api/v1/equipments")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class EquipmentsController(EquipmentService service) : ControllerBase
{
    /// <summary>一覧。sort: code（既定）/ name / location / updatedDesc</summary>
    [HttpGet]
    public Task<PagedResult<EquipmentDto>> Search([FromQuery] EquipmentQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<EquipmentDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<EquipmentDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<EquipmentDto>> Create(CreateEquipmentRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public Task<EquipmentDto> Update(Guid id, UpdateEquipmentRequest request, CancellationToken ct)
        => service.UpdateAsync(id, request, ct);
}
