using Microsoft.AspNetCore.Identity;

namespace FacilityInspection.Infrastructure.Identity;

/// <summary>認証主体。UserName にログインIDを置く。業務上の担当者情報は Operator に置く（詳細設計書 10.1）。</summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
}
