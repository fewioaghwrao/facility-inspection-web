using System.Security.Claims;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FacilityInspection.Infrastructure.Identity;

/// <summary>
/// Cookie に OperatorId と表示名を載せる。SecurityStamp 検証時にも再生成されるため、ロール変更が反映される。
/// </summary>
public sealed class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> options,
    InspectionDbContext db)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var op = await db.Operators.AsNoTracking()
            .Where(o => o.AuthUserId == user.Id)
            .Select(o => new { o.Id, o.DisplayName })
            .SingleOrDefaultAsync();
        if (op is not null)
        {
            identity.AddClaim(new Claim(AppClaimTypes.OperatorId, op.Id.ToString()));
            identity.AddClaim(new Claim(AppClaimTypes.DisplayName, op.DisplayName));
        }

        return identity;
    }
}
