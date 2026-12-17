using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;

namespace FacilityInspection.Desktop.Controls;

/// <summary>画面全体で使う色（frontend/app/globals.css と同じ値）。</summary>
public static class Palette
{
    public static readonly Color Steel = Color.Parse("#eef1f4");
    public static readonly Color SteelDeep = Color.Parse("#dfe4ea");
    public static readonly Color Surface = Colors.White;
    public static readonly Color Ink = Color.Parse("#1d2935");
    public static readonly Color InkMuted = Color.Parse("#556372");
    public static readonly Color Line = Color.Parse("#c6ced7");
    public static readonly Color LineStrong = Color.Parse("#8f9ba8");
    public static readonly Color Primary = Color.Parse("#255d9f");
    public static readonly Color PrimaryDeep = Color.Parse("#1b4678");
    public static readonly Color Danger = Color.Parse("#be1e2d");
    public static readonly Color DangerSoft = Color.Parse("#fbe9ea");
    public static readonly Color Caution = Color.Parse("#f0b800");
    public static readonly Color CautionSoft = Color.Parse("#fff6d6");
    public static readonly Color CautionInk = Color.Parse("#6b5200");
    public static readonly Color Safe = Color.Parse("#1f7a52");
    public static readonly Color SafeSoft = Color.Parse("#e3f3ea");
    public static readonly Color InfoSoft = Color.Parse("#e6eef8");

    /// <summary>
    /// 設備種別の識別帯。JIS Z 9102（配管系の識別表示）の識別色にならい、扱う流体の系統で色を分ける：
    /// 圧縮空気＝白、冷却水＝青、換気（空気）＝白に近い青灰、集塵（粉じんを含む空気）＝砂色、その他＝灰紫。
    /// </summary>
    public static Color Band(EquipmentType type) => type switch
    {
        EquipmentType.AirCompressor => Color.Parse("#dde3e9"),
        EquipmentType.CoolingWaterPump => Color.Parse("#2f6db5"),
        EquipmentType.Ventilation => Color.Parse("#b9c8d6"),
        EquipmentType.DustCollector => Color.Parse("#b9a385"),
        _ => Color.Parse("#8c7f9e"),
    };
}

/// <summary>XAML から使う変換。</summary>
public static class Converters
{
    public static readonly IValueConverter BandBrush = new FuncValueConverter<EquipmentType, IBrush>(t => new SolidColorBrush(Palette.Band(t)));

    public static readonly IValueConverter EquipmentTypeLabel = new FuncValueConverter<EquipmentType, string>(Labels.EquipmentType);
}

public enum ChipTone { Neutral, Caution, Info, Danger, Safe }

/// <summary>状態チップ（記号＋文言で、色だけに頼らない）。</summary>
public class Chip : Border
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<Chip, string?>(nameof(Text));
    public static readonly StyledProperty<ChipTone> ToneProperty = AvaloniaProperty.Register<Chip, ChipTone>(nameof(Tone));

    private readonly TextBlock _text = new()
    {
        FontSize = 12.5,
        FontWeight = FontWeight.Bold,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public Chip()
    {
        CornerRadius = new CornerRadius(999);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(9, 2);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Child = _text;
        Apply();
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public ChipTone Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == ToneProperty)
        {
            Apply();
        }
    }

    protected void Apply()
    {
        var (fg, bg) = Tone switch
        {
            ChipTone.Caution => (Palette.CautionInk, Palette.CautionSoft),
            ChipTone.Info => (Palette.PrimaryDeep, Palette.InfoSoft),
            ChipTone.Danger => (Palette.Danger, Palette.DangerSoft),
            ChipTone.Safe => (Palette.Safe, Palette.SafeSoft),
            _ => (Palette.InkMuted, Palette.Surface),
        };
        var brush = new SolidColorBrush(fg);
        _text.Foreground = brush;
        _text.Text = Text;
        BorderBrush = brush;
        Background = new SolidColorBrush(bg);
    }
}

/// <summary>点検の状態バッジ。</summary>
public sealed class StatusBadge : Chip
{
    public static readonly StyledProperty<InspectionStatus> StatusProperty = AvaloniaProperty.Register<StatusBadge, InspectionStatus>(nameof(Status));

    public StatusBadge() => Update();

    public InspectionStatus Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StatusProperty)
        {
            Update();
        }
    }

    private void Update()
    {
        var meta = Labels.Status(Status);
        Tone = Status switch
        {
            InspectionStatus.InProgress => ChipTone.Caution,
            InspectionStatus.Completed => ChipTone.Info,
            InspectionStatus.Returned => ChipTone.Danger,
            InspectionStatus.Approved => ChipTone.Safe,
            _ => ChipTone.Neutral,
        };
        Text = $"{meta.Mark} {meta.Label}";
    }
}

/// <summary>判定基準の範囲と入力値の位置。閾値外は範囲の外側に赤で出る。</summary>
public sealed class RangeGauge : Control
{
    public static readonly StyledProperty<double?> MinimumProperty = AvaloniaProperty.Register<RangeGauge, double?>(nameof(Minimum));
    public static readonly StyledProperty<double?> MaximumProperty = AvaloniaProperty.Register<RangeGauge, double?>(nameof(Maximum));
    public static readonly StyledProperty<double?> ValueProperty = AvaloniaProperty.Register<RangeGauge, double?>(nameof(Value));

    static RangeGauge()
    {
        AffectsRender<RangeGauge>(MinimumProperty, MaximumProperty, ValueProperty);
    }

    public RangeGauge()
    {
        Height = 22;
    }

    public double? Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double? Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || (Minimum is null && Maximum is null))
        {
            return;
        }

        var g = Judge.Gauge(Value ?? Minimum ?? Maximum ?? 0, Minimum, Maximum);
        var trackTop = (h - 12) / 2;
        context.DrawRectangle(new SolidColorBrush(Palette.SteelDeep), null, new Rect(0, trackTop, w, 12), 6, 6);
        context.DrawRectangle(new SolidColorBrush(Palette.Safe, 0.35), null, new Rect(g.Low * w, trackTop, Math.Max(0, (g.High - g.Low) * w), 12), 6, 6);
        if (Value is { } v)
        {
            var outOfRange = (Minimum is { } lo && v < lo) || (Maximum is { } hi && v > hi);
            var x = Math.Clamp(g.Position * w, 3, w - 3);
            context.DrawRectangle(new SolidColorBrush(outOfRange ? Palette.Danger : Palette.Ink), null, new Rect(x - 3, 0, 6, h), 2, 2);
        }
    }
}

/// <summary>1本の帯で内訳を見せる（ダッシュボードの進捗）。</summary>
public sealed class StackedBar : Control
{
    public static readonly StyledProperty<IReadOnlyList<BarSegment>?> SegmentsProperty =
        AvaloniaProperty.Register<StackedBar, IReadOnlyList<BarSegment>?>(nameof(Segments));

    static StackedBar()
    {
        AffectsRender<StackedBar>(SegmentsProperty);
    }

    public StackedBar()
    {
        Height = 24;
    }

    public IReadOnlyList<BarSegment>? Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        var segments = Segments ?? [];
        var total = segments.Sum(s => s.Count);
        using (context.PushClip(new RoundedRect(bounds, 6)))
        {
            context.FillRectangle(new SolidColorBrush(Palette.Steel), bounds);
            var x = 0.0;
            foreach (var s in segments)
            {
                if (total == 0 || s.Count == 0)
                {
                    continue;
                }

                var width = bounds.Width * s.Count / total;
                context.FillRectangle(new SolidColorBrush(s.Color), new Rect(x, 0, width, bounds.Height));
                x += width;
            }
        }

        context.DrawRectangle(null, new Pen(new SolidColorBrush(Palette.Line)), bounds.Deflate(0.5), 6, 6);
    }
}

public sealed record BarSegment(string Label, int Count, Color Color)
{
    public IBrush Brush => new SolidColorBrush(Color);

    public string CountText => Count.ToString(CultureInfo.InvariantCulture);
}
