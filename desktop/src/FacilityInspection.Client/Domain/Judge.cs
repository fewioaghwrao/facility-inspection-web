using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FacilityInspection.Client.Api;

namespace FacilityInspection.Client.Domain;

/// <summary>数値入力の解釈結果。空なら Value=null・IsValid=true、不正なら IsValid=false。</summary>
public readonly record struct NumericInput(bool IsValid, decimal? Value)
{
    public static readonly NumericInput Empty = new(true, null);
    public static readonly NumericInput Invalid = new(false, null);
}

/// <summary>範囲ゲージ上の位置（0～1）。</summary>
public readonly record struct GaugePosition(double Position, double Low, double High);

/// <summary>画面表示用の異常判定など（frontend/lib/judge.ts の移植）。</summary>
public static partial class Judge
{
    /// <summary>
    /// 画面表示用の異常判定（サーバーと同じ規則：false 選択・閾値外。境界値は正常。テキストは判定しない）。
    /// 確定値はサーバーが再計算した IsAbnormal を正とする（詳細設計書 6.2）。
    /// </summary>
    public static bool PreviewAbnormal(InputType inputType, bool? checkValue, decimal? numericValue, decimal? min, decimal? max)
        => inputType switch
        {
            InputType.NormalAbnormal or InputType.DoneNotDone => checkValue == false,
            InputType.Numeric => numericValue is { } v && ((min is { } lo && v < lo) || (max is { } hi && v > hi)),
            _ => false,
        };

    /// <summary>入力中の数値文字列を解釈する（全角数字・全角ピリオド・全角マイナス・カンマを許容）。</summary>
    public static NumericInput ParseNumericInput(string? text)
    {
        var sb = new StringBuilder();
        foreach (var c in (text ?? string.Empty).Trim())
        {
            sb.Append(c switch
            {
                >= '０' and <= '９' => (char)(c - '０' + '0'),
                '．' => '.',
                '－' => '-',
                _ => c,
            });
        }

        var normalized = sb.ToString().Replace(",", string.Empty, StringComparison.Ordinal);
        if (normalized.Length == 0)
        {
            return NumericInput.Empty;
        }

        if (!NumberPattern().IsMatch(normalized))
        {
            return NumericInput.Invalid;
        }

        return decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? new NumericInput(true, value)
            : NumericInput.Invalid;
    }

    /// <summary>範囲ゲージ上の位置。下限・上限の外側に余白を取り、閾値外も見えるようにする。</summary>
    public static GaugePosition Gauge(double value, double? min, double? max)
    {
        var lo = min ?? (max is { } mx ? mx - Math.Abs(mx) * 0.5 - 1 : 0);
        var hi = max ?? (min is { } mn ? mn + Math.Abs(mn) * 0.5 + 1 : 1);
        var span = hi - lo;
        if (span == 0)
        {
            span = 1;
        }

        var start = lo - span * 0.25;
        var end = hi + span * 0.25;
        static double Clamp(double v) => Math.Min(1, Math.Max(0, v));
        return new GaugePosition(Clamp((value - start) / (end - start)), Clamp((lo - start) / (end - start)), Clamp((hi - start) / (end - start)));
    }

    [GeneratedRegex(@"^-?\d+(\.\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();
}
