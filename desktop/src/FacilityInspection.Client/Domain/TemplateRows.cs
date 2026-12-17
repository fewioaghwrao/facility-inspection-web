using FacilityInspection.Client.Api;

namespace FacilityInspection.Client.Domain;

/// <summary>点検票の編集欄の1行（入力途中の文字列のまま持つ）</summary>
public sealed record TemplateRow(
    string Key,
    string ItemName,
    InputType InputType,
    string Unit,
    string Min,
    string Max,
    bool IsRequired,
    bool IsActive,
    string Description)
{
    public static TemplateRow Empty(string key) => new(key, string.Empty, InputType.NormalAbnormal, string.Empty, string.Empty, string.Empty, true, true, string.Empty);

    /// <summary>入力種別を変えたときの変更。数値以外にしたら単位・下限・上限を消す（隠れた値を送らない）</summary>
    public TemplateRow WithInputType(InputType inputType)
        => inputType == InputType.Numeric ? this with { InputType = inputType } : this with { InputType = inputType, Unit = string.Empty, Min = string.Empty, Max = string.Empty };
}

public sealed record TemplateBuildResult(IReadOnlyList<TemplateItemInput> Items, IReadOnlyDictionary<string, string> Errors)
{
    public bool Ok => Errors.Count == 0;
}

/// <summary>点検票の編集ロジック（frontend/features/admin/masters/templateRows.ts の移植）。</summary>
public static class TemplateRows
{
    public static IReadOnlyList<TemplateRow> ToRows(TemplateDetail t)
        => t.Items.Select(i => new TemplateRow(
            i.Id.ToString(),
            i.ItemName,
            i.InputType,
            i.Unit ?? string.Empty,
            Format.NumberForInput(i.MinimumValue),
            Format.NumberForInput(i.MaximumValue),
            i.IsRequired,
            i.IsActive,
            i.Description ?? string.Empty)).ToList();

    /// <summary>
    /// 編集欄から送信用の項目を作る。誤りがあれば行の key ごとの文言を返す。
    /// 並び順は画面の順（displayOrder = 位置）。数値以外の単位・基準は送らない。
    /// </summary>
    public static TemplateBuildResult Build(IReadOnlyList<TemplateRow> rows)
    {
        var errors = new Dictionary<string, string>();
        var items = new List<TemplateItemInput>();
        for (var index = 0; index < rows.Count; index++)
        {
            var r = rows[index];
            var numeric = r.InputType == InputType.Numeric;
            var min = numeric ? Judge.ParseNumericInput(r.Min) : NumericInput.Empty;
            var max = numeric ? Judge.ParseNumericInput(r.Max) : NumericInput.Empty;
            if (string.IsNullOrWhiteSpace(r.ItemName))
            {
                errors[r.Key] = "項目名を入力してください。";
            }
            else if (!min.IsValid || !max.IsValid)
            {
                errors[r.Key] = "下限・上限は数値で入力してください。";
            }
            else if (min.Value is { } lo && max.Value is { } hi && lo > hi)
            {
                errors[r.Key] = "下限は上限以下にしてください。";
            }

            items.Add(new TemplateItemInput(
                r.ItemName.Trim(),
                r.InputType,
                numeric ? InspectionValues.NullIfBlank(r.Unit) : null,
                min.Value,
                max.Value,
                index,
                r.IsRequired,
                r.IsActive,
                InspectionValues.NullIfBlank(r.Description)));
        }

        return new TemplateBuildResult(items, errors);
    }

    /// <summary>index の行を delta だけ動かした新しい並び（範囲外なら元のまま）</summary>
    public static IReadOnlyList<T> Move<T>(IReadOnlyList<T> rows, int index, int delta)
    {
        var to = index + delta;
        if (index < 0 || index >= rows.Count || to < 0 || to >= rows.Count)
        {
            return rows;
        }

        var next = rows.ToList();
        var row = next[index];
        next.RemoveAt(index);
        next.Insert(to, row);
        return next;
    }

    /// <summary>公開済み版の表示用：判定基準の文言</summary>
    public static string RangeLabel(decimal? min, decimal? max, string? unit)
        => Format.Range(min, max, unit) ?? (string.IsNullOrEmpty(unit) ? "（基準なし）" : $"（{unit}）");
}

/// <summary>予定フォームの補助（frontend/features/admin/scheduleForm.ts の移植）。</summary>
public static class ScheduleForm
{
    /// <summary>新規作成の初期日付。過去の日を開いていても予定は当日以降しか作れないので当日にする</summary>
    public static DateOnly InitialDate(DateOnly defaultDate, DateOnly today) => defaultDate < today ? today : defaultDate;

    /// <summary>設備に合う点検票（設備未選択なら全件）</summary>
    public static IReadOnlyList<TemplateSummary> TemplatesFor(IEnumerable<TemplateSummary> templates, EquipmentType? equipmentType)
        => templates.Where(t => equipmentType is null || t.EquipmentType == equipmentType).ToList();

    /// <summary>
    /// 設備を選び直したときの点検票の選択。
    /// 今の点検票が新しい設備の種別に合えばそのまま、合わなければ外す。ただし合う有効版が1つだけならそれを選ぶ。
    /// </summary>
    public static Guid? TemplateAfterEquipmentChange(IReadOnlyList<TemplateSummary> templates, Guid? currentTemplateId, EquipmentType? next)
    {
        if (next is null)
        {
            return null;
        }

        var current = templates.FirstOrDefault(t => t.Id == currentTemplateId);
        if (current is not null && current.EquipmentType == next)
        {
            return current.Id;
        }

        var matching = TemplatesFor(templates, next);
        return matching.Count == 1 ? matching[0].Id : null;
    }
}
