using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.InspectionTemplates;

namespace FacilityInspection.Domain.Inspections;

/// <summary>
/// 項目別結果。点検開始時にテンプレート項目のスナップショット（判定基準含む）として空値で作成する（詳細設計書 4.11）。
/// </summary>
public sealed class InspectionResult : EntityBase
{
    public const int ItemNameMaxLength = 200;
    public const int UnitMaxLength = 50;
    public const int TextMaxLength = 1000;
    public const int CommentMaxLength = 1000;

    private InspectionResult()
    {
        ItemName = null!;
    }

    internal InspectionResult(Guid id, Guid inspectionId, InspectionTemplateItem item, DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        InspectionId = Guard.NotEmpty(inspectionId, nameof(InspectionId));
        InspectionTemplateItemId = item.Id;
        DisplayOrder = item.DisplayOrder;
        ItemName = item.ItemName;
        InputType = item.InputType;
        Unit = item.Unit;
        MinimumValueSnapshot = item.MinimumValue;
        MaximumValueSnapshot = item.MaximumValue;
        IsAbnormal = false;
    }

    public Guid InspectionId { get; private set; }

    public Guid InspectionTemplateItemId { get; private set; }

    public int DisplayOrder { get; private set; }

    public string ItemName { get; private set; }

    public InspectionInputType InputType { get; private set; }

    public string? Unit { get; private set; }

    public decimal? MinimumValueSnapshot { get; private set; }

    public decimal? MaximumValueSnapshot { get; private set; }

    public bool? CheckValue { get; private set; }

    public decimal? NumericValue { get; private set; }

    public string? TextValue { get; private set; }

    public bool IsAbnormal { get; private set; }

    public string? Comment { get; private set; }

    public bool HasValue => InputType switch
    {
        InspectionInputType.NormalAbnormal or InspectionInputType.DoneNotDone => CheckValue is not null,
        InspectionInputType.Numeric => NumericValue is not null,
        InspectionInputType.Text => !string.IsNullOrWhiteSpace(TextValue),
        _ => false,
    };

    /// <summary>
    /// 値を設定し、異常判定をサーバー側で再計算する。型と異なる値の同時指定は拒否する（要件定義書 5.3）。
    /// </summary>
    internal bool SetValue(ResultInput input, DateTimeOffset nowUtc)
    {
        var text = string.IsNullOrWhiteSpace(input.TextValue) ? null : input.TextValue.Trim();
        switch (InputType)
        {
            case InspectionInputType.NormalAbnormal:
            case InspectionInputType.DoneNotDone:
                RejectIf(input.NumericValue is not null || text is not null);
                break;
            case InspectionInputType.Numeric:
                RejectIf(input.CheckValue is not null || text is not null);
                break;
            case InspectionInputType.Text:
                RejectIf(input.CheckValue is not null || input.NumericValue is not null);
                if (text is { Length: > TextMaxLength })
                {
                    throw new DomainException(DomainErrorCodes.ValidationFailed, $"「{ItemName}」は{TextMaxLength}文字以内で入力してください。");
                }

                break;
        }

        var numeric = DecimalRules.EnsureFits(input.NumericValue, ItemName);
        var comment = string.IsNullOrWhiteSpace(input.Comment) ? null : input.Comment.Trim();
        if (comment is { Length: > CommentMaxLength })
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"コメントは{CommentMaxLength}文字以内で入力してください。");
        }

        var changed = CheckValue != input.CheckValue || NumericValue != numeric || TextValue != text || Comment != comment;
        CheckValue = input.CheckValue;
        NumericValue = numeric;
        TextValue = text;
        Comment = comment;
        IsAbnormal = AbnormalJudge.IsAbnormal(InputType, CheckValue, NumericValue, MinimumValueSnapshot, MaximumValueSnapshot);
        if (changed)
        {
            Touch(nowUtc);
        }

        return changed;

        void RejectIf(bool condition)
        {
            if (condition)
            {
                throw new DomainException(DomainErrorCodes.ValidationFailed, $"「{ItemName}」の入力種別（{InputType}）と異なる値が指定されました。");
            }
        }
    }
}

public sealed record ResultInput(Guid TemplateItemId, bool? CheckValue, decimal? NumericValue, string? TextValue, string? Comment);

public static class AbnormalJudge
{
    /// <summary>false選択・閾値外を異常とし、テキストは自動判定しない。境界値は正常。</summary>
    public static bool IsAbnormal(
        InspectionInputType inputType,
        bool? checkValue,
        decimal? numericValue,
        decimal? minimum,
        decimal? maximum) => inputType switch
        {
            InspectionInputType.NormalAbnormal or InspectionInputType.DoneNotDone => checkValue == false,
            InspectionInputType.Numeric => numericValue is { } v && ((minimum is { } min && v < min) || (maximum is { } max && v > max)),
            _ => false,
        };
}
