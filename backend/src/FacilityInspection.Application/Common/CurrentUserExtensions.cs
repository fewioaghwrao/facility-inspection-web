using FacilityInspection.Application.Abstractions;
using FacilityInspection.Domain.Operators;

namespace FacilityInspection.Application.Common;

public static class CurrentUserExtensions
{
    /// <summary>API の Policy に加え、ユースケース側でもロールを検査する（UI・入口だけに頼らない）。</summary>
    public static void EnsureManager(this ICurrentUser user)
    {
        if (!user.IsInRole(RoleNames.MaintenanceManager))
        {
            throw new ForbiddenException();
        }
    }
}
