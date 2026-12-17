using FacilityInspection.Client.Api;

namespace FacilityInspection.Client.Domain;

/// <summary>画面上の入力値。数値は入力途中の文字列のまま持つ。</summary>
public sealed record ItemValue(bool? Check, string Numeric, string Text, string Comment)
{
    public static readonly ItemValue Empty = new(null, string.Empty, string.Empty, string.Empty);

    public static ItemValue From(InspectionResult r)
        => new(r.CheckValue, Format.NumberForInput(r.NumericValue), r.TextValue ?? string.Empty, r.Comment ?? string.Empty);

    /// <summary>前後の空白を除いて同じ内容か（未保存の判定用）。</summary>
    public bool SameAs(ItemValue other)
        => Check == other.Check
           && Numeric.Trim() == other.Numeric.Trim()
           && Text.Trim() == other.Text.Trim()
           && Comment.Trim() == other.Comment.Trim();
}

/// <summary>下書き本文の組み立て結果。</summary>
public sealed record DraftBuildResult(IReadOnlyList<DraftItem>? Items, IReadOnlyDictionary<Guid, string> Invalid)
{
    public bool Ok => Items is not null;
}

/// <summary>点検入力のロジック（frontend/features/inspections/values.ts の移植）。キーはテンプレート項目ID。</summary>
public static class InspectionValues
{
    public static Dictionary<Guid, ItemValue> FromResults(IEnumerable<InspectionResult> results)
        => results.ToDictionary(r => r.TemplateItemId, ItemValue.From);

    public static bool Same(IReadOnlyDictionary<Guid, ItemValue> a, IReadOnlyDictionary<Guid, ItemValue> b)
    {
        foreach (var key in a.Keys.Union(b.Keys))
        {
            if (!a.TryGetValue(key, out var x) || !b.TryGetValue(key, out var y) || !x.SameAs(y))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 下書き本文（全項目スナップショット：詳細設計書 6.4）。入力種別ごとに該当する値だけを送る。
    /// 数値として読めない入力は送信前に止める。
    /// </summary>
    public static DraftBuildResult BuildDraftItems(IEnumerable<InspectionResult> results, IReadOnlyDictionary<Guid, ItemValue> values)
    {
        var invalid = new Dictionary<Guid, string>();
        var items = new List<DraftItem>();
        foreach (var r in results)
        {
            var v = values.TryGetValue(r.TemplateItemId, out var found) ? found : ItemValue.Empty;
            decimal? numericValue = null;
            if (r.InputType == InputType.Numeric)
            {
                var parsed = Judge.ParseNumericInput(v.Numeric);
                if (!parsed.IsValid)
                {
                    invalid[r.TemplateItemId] = "数値で入力してください（例：0.72）。";
                }
                else
                {
                    numericValue = parsed.Value;
                }
            }

            items.Add(new DraftItem(
                r.TemplateItemId,
                r.InputType is InputType.NormalAbnormal or InputType.DoneNotDone ? v.Check : null,
                numericValue,
                r.InputType == InputType.Text ? NullIfBlank(v.Text) : null,
                NullIfBlank(v.Comment)));
        }

        return invalid.Count > 0 ? new DraftBuildResult(null, invalid) : new DraftBuildResult(items, invalid);
    }

    /// <summary>必須項目の未入力（完了前の画面チェック。最終判定はサーバー）。</summary>
    public static IReadOnlyList<string> MissingRequired(IEnumerable<InspectionResult> results, IReadOnlyDictionary<Guid, ItemValue> values)
        => results
            .Where(r => r.IsRequired)
            .Where(r =>
            {
                if (!values.TryGetValue(r.TemplateItemId, out var v))
                {
                    return true;
                }

                return r.InputType switch
                {
                    InputType.NormalAbnormal or InputType.DoneNotDone => v.Check is null,
                    InputType.Numeric => v.Numeric.Trim().Length == 0,
                    _ => v.Text.Trim().Length == 0,
                };
            })
            .Select(r => r.ItemName)
            .ToList();

    /// <summary>開始の取消ができるか：初回の開始で、何も保存されていない（サーバーでも同じ条件を確認する）。</summary>
    public static bool CanCancelStart(InspectionDetail d, bool dirty)
        => d.Status == InspectionStatus.InProgress
           && d.CompletedAtUtc is null
           && !dirty
           && d.Results.All(r => r.CheckValue is null && r.NumericValue is null && string.IsNullOrWhiteSpace(r.TextValue) && string.IsNullOrWhiteSpace(r.Comment) && r.Photos.Count == 0);

    public static string? NullIfBlank(string? value)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }
}
