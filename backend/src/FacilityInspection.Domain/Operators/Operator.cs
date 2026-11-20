using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.Operators;

/// <summary>
/// 業務上の担当者。ログインID・パスワード・ロールは Identity 側に置き、ここには重複保存しない（詳細設計書 4.6）。
/// </summary>
public sealed class Operator : EntityBase
{
    public const int DisplayNameMaxLength = 100;

    private Operator()
    {
        DisplayName = null!;
    }

    public Operator(Guid id, Guid authUserId, string displayName, DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        AuthUserId = Guard.NotEmpty(authUserId, nameof(AuthUserId));
        DisplayName = Guard.Required(displayName, DisplayNameMaxLength, "表示名");
        IsActive = true;
    }

    public Guid AuthUserId { get; private set; }

    public string DisplayName { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset? LastLoginAtUtc { get; private set; }

    public void Rename(string displayName, DateTimeOffset nowUtc)
    {
        DisplayName = Guard.Required(displayName, DisplayNameMaxLength, "表示名");
        Touch(nowUtc);
    }

    public void Activate(DateTimeOffset nowUtc)
    {
        IsActive = true;
        Touch(nowUtc);
    }

    public void Deactivate(DateTimeOffset nowUtc)
    {
        IsActive = false;
        Touch(nowUtc);
    }

    public void RecordLogin(DateTimeOffset nowUtc) => LastLoginAtUtc = Guard.Utc(nowUtc);
}
