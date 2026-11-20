namespace FacilityInspection.Domain.Operators;

/// <summary>API表示用の論理ロール。認可の正本は Identity Roles（<see cref="RoleNames"/>）。</summary>
public enum OperatorRole : short
{
    Inspector = 1,
    MaintenanceManager = 2,
}

public static class RoleNames
{
    public const string Inspector = nameof(OperatorRole.Inspector);
    public const string MaintenanceManager = nameof(OperatorRole.MaintenanceManager);

    public static readonly IReadOnlyList<string> All = [Inspector, MaintenanceManager];

    public static OperatorRole? ToRole(string? roleName) => roleName switch
    {
        Inspector => OperatorRole.Inspector,
        MaintenanceManager => OperatorRole.MaintenanceManager,
        _ => null,
    };
}
