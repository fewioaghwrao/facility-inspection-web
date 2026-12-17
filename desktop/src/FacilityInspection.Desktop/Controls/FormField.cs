using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace FacilityInspection.Desktop.Controls;

/// <summary>
/// ラベル・ヒント・エラー付きの入力欄の枠（FormDialog の Field に相当）。
/// XAML では中に入力部品を1つ置く：<c>&lt;c:FormField Label="工場名" IsRequired="True" Error="{Binding NameError}"&gt;&lt;TextBox .../&gt;&lt;/c:FormField&gt;</c>
/// </summary>
public sealed class FormField : StackPanel
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<FormField, string?>(nameof(Label));
    public static readonly StyledProperty<bool> IsRequiredProperty = AvaloniaProperty.Register<FormField, bool>(nameof(IsRequired));
    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<FormField, string?>(nameof(Hint));
    public static readonly StyledProperty<string?> ErrorProperty = AvaloniaProperty.Register<FormField, string?>(nameof(Error));

    private readonly TextBlock _label = new() { FontWeight = FontWeight.Bold, FontSize = 14 };
    private readonly TextBlock _required = new() { Text = "必須", FontSize = 12, Foreground = new SolidColorBrush(Palette.InkMuted), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _hint = new() { FontSize = 12, Foreground = new SolidColorBrush(Palette.InkMuted), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _error = new() { FontSize = 13, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Palette.Danger), TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _header;

    public FormField()
    {
        Spacing = 4;
        _header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _label, _required } };
    }

    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public bool IsRequired
    {
        get => GetValue(IsRequiredProperty);
        set => SetValue(IsRequiredProperty, value);
    }

    public string? Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public string? Error
    {
        get => GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        // XAML の中身（入力部品）を挟むように、見出しを先頭に、ヒントとエラーを末尾に置く
        Children.Insert(0, _header);
        Children.Add(_hint);
        Children.Add(_error);
        Update();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LabelProperty || change.Property == IsRequiredProperty || change.Property == HintProperty || change.Property == ErrorProperty)
        {
            Update();
        }
    }

    private void Update()
    {
        _label.Text = Label;
        _header.IsVisible = !string.IsNullOrEmpty(Label);
        _required.IsVisible = IsRequired;
        var hasError = !string.IsNullOrEmpty(Error);
        _error.Text = Error;
        _error.IsVisible = hasError;
        _hint.Text = Hint;
        _hint.IsVisible = !hasError && !string.IsNullOrEmpty(Hint);
    }
}
