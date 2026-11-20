using System.Security.Claims;
using FacilityInspection.Api.Middleware;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Infrastructure.Identity;

namespace FacilityInspection.Api.Security;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? AuthUserId => ParseGuid(ClaimTypes.NameIdentifier);

    public Guid? OperatorId => ParseGuid(AppClaimTypes.OperatorId);

    public string? DisplayName => IsAuthenticated ? Principal!.FindFirstValue(AppClaimTypes.DisplayName) : null;

    public string? CorrelationId => accessor.HttpContext is { } ctx ? CorrelationIdMiddleware.Get(ctx) : null;

    public bool IsInRole(string roleName) => IsAuthenticated && Principal!.IsInRole(roleName);

    private Guid? ParseGuid(string claimType)
        => IsAuthenticated && Guid.TryParse(Principal!.FindFirstValue(claimType), out var id) ? id : null;
}
