namespace FacilityInspection.Domain.Common;

/// <summary>numeric(18,4) に収まるかの検証。</summary>
public static class DecimalRules
{
    public const int Precision = 18;
    public const int Scale = 4;

    private static readonly decimal MaxAbs = 99_999_999_999_999.9999m; // 整数部14桁＋小数4桁

    public static decimal? EnsureFits(decimal? value, string field)
    {
        if (value is null)
        {
            return null;
        }

        var v = value.Value;
        if (Math.Abs(v) > MaxAbs || (v.Scale > Scale && decimal.Round(v, Scale) != v))
        {
            throw new DomainException(
                DomainErrorCodes.ValidationFailed,
                $"{field} は整数部{Precision - Scale}桁・小数部{Scale}桁以内で入力してください。");
        }

        return decimal.Round(v, Scale);
    }
}
