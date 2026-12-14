using Avalonia.Controls;
using Avalonia.Input;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.Views.Member;

public partial class InspectionEntryView : UserControl
{
    public InspectionEntryView()
    {
        InitializeComponent();
    }

    /// <summary>Ctrl+S（macOS は ⌘S）で下書き保存。</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.S && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            && DataContext is InspectionEntryViewModel vm && vm.SaveDraftCommand.CanExecute(null))
        {
            vm.SaveDraftCommand.Execute(null);
            e.Handled = true;
        }
    }
}
