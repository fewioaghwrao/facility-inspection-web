using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using FacilityInspection.Desktop.ViewModels;

namespace FacilityInspection.Desktop.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // 前回のログインIDがあればパスワード欄から入力できるようにする
        Dispatcher.UIThread.Post(() =>
        {
            var hasLoginId = DataContext is LoginViewModel vm && vm.LoginId.Length > 0;
            (hasLoginId ? PasswordBox : LoginIdBox).Focus();
        });
    }
}
