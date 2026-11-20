namespace FacilityInspection.Domain.Common;

internal static class Guard
{
    public static Guid NotEmpty(Guid value, string field)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException(DomainErrorCodes.InvalidId, $"{field} が空です。");
        }

        return value;
    }

    public static string Required(string? value, int maxLength, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"{field} は必須です。");
        }

        return MaxLength(trimmed, maxLength, field);
    }

    public static string? Optional(string? value, int maxLength, string field)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : MaxLength(trimmed, maxLength, field);
    }

    /// <summary>コード値の正規化（Trim＋UpperInvariant）。詳細設計書 4.3 ほか。</summary>
    public static string Code(string? value, int maxLength, string field)
        => Required(value, maxLength, field).ToUpperInvariant();

    public static DateTimeOffset Utc(DateTimeOffset value)
        => value.Offset == TimeSpan.Zero ? value : value.ToUniversalTime();

    public static int NonNegative(int value, string field)
    {
        if (value < 0)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"{field} は0以上で指定してください。");
        }

        return value;
    }

    public static T Defined<T>(T value, string field)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"{field} に未定義の値が指定されました。");
        }

        return value;
    }

    private static string MaxLength(string value, int maxLength, string field)
    {
        if (value.Length > maxLength)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"{field} は{maxLength}文字以内で入力してください。");
        }

        return value;
    }
}
