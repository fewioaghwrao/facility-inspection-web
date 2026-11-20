using FacilityInspection.Api.Security;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Operators;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Controllers;

/// <summary>担当者管理（WEB-ADM-012）。有効な保全管理者を0名にする変更は 409 last_manager。</summary>
[ApiController]
[Route("api/v1/operators")]
[Authorize(Policy = AuthorizationPolicies.MaintenanceManagerOnly)]
[Produces("application/json")]
public sealed class OperatorsController(OperatorService service) : ControllerBase
{
    /// <summary>一覧。sort: loginId（既定）/ displayName / lastLoginDesc</summary>
    [HttpGet]
    public Task<PagedResult<OperatorDto>> Search([FromQuery] OperatorQuery query, CancellationToken ct)
        => service.SearchAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<OperatorDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<OperatorDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<OperatorDto>> Create(CreateOperatorRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>表示名・ロールの変更。ロール変更は既存セッションにも反映される。</summary>
    [HttpPut("{id:guid}")]
    public Task<OperatorDto> Update(Guid id, UpdateOperatorRequest request, CancellationToken ct)
        => service.UpdateAsync(id, request, ct);

    /// <summary>有効・無効の切替。無効化すると既存セッションも失効する。</summary>
    [HttpPatch("{id:guid}/active")]
    public Task<OperatorDto> SetActive(Guid id, SetActiveRequest request, CancellationToken ct)
        => service.SetActiveAsync(id, request, ct);

    /// <summary>管理者によるパスワード再設定（ロックアウトも解除）。</summary>
    [HttpPost("{id:guid}/password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        await service.ResetPasswordAsync(id, request, ct);
        return NoContent();
    }
}
