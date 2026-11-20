using FacilityInspection.Domain.Operators;

namespace FacilityInspection.Api.Security;

/// <summary>基本設計書 5.2 の入口ロール検査。個別点検の所有権は Application で検査する。</summary>
public static class AuthorizationPolicies
{
    public const string InspectorOnly = nameof(InspectorOnly);
    public const string MaintenanceManagerOnly = nameof(MaintenanceManagerOnly);

    public static IServiceCollection AddAppAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            // [AllowAnonymous] 以外はすべて認証必須
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build())
            .AddPolicy(InspectorOnly, p => p.RequireAuthenticatedUser().RequireRole(RoleNames.Inspector))
            .AddPolicy(MaintenanceManagerOnly, p => p.RequireAuthenticatedUser().RequireRole(RoleNames.MaintenanceManager));
        return services;
    }
}
