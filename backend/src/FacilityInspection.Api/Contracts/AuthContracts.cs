using System.ComponentModel.DataAnnotations;

namespace FacilityInspection.Api.Contracts;

public sealed record LoginRequest(
    [Required, StringLength(256)] string LoginId,
    [Required, StringLength(256)] string Password);

/// <param name="Role">Inspector / MaintenanceManager。Identity Roles を正本として集約した表示用値。</param>
public sealed record MeResponse(Guid OperatorId, string LoginId, string DisplayName, string? Role);

public sealed record CsrfTokenResponse(string Token, string HeaderName);
