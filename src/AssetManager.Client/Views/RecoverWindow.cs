using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>Đặt lại mật khẩu kế toán bằng mã khôi phục (mục 5.2). Mã mới được hiện một lần sau khi đặt lại.</summary>
public sealed class RecoverWindow : Window
{
    private readonly ApiClient _api;
    private readonly TextBox _username;
    private readonly TextBox _recoveryKey;
    private readonly PasswordBox _newPassword;
    private readonly PasswordBox _confirm;
    private readonly TextBlock _error;
    private readonly Button _save;

    public RecoverWindow(ApiClient api, string username)
    {
        _api = api;
        Title = "Đặt lại mật khẩu";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _username = new TextBox { Text = username, Margin = new Thickness(0, 0, 0, 8) };
        _recoveryKey = new TextBox { Margin = new Thickness(0, 0, 0, 8), FontFamily = new System.Windows.Media.FontFamily("Consolas") };
        _newPassword = new PasswordBox { Margin = new Thickness(0, 0, 0, 8) };
        _confirm = new PasswordBox { Margin = new Thickness(0, 0, 0, 8) };
        _error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        _save = new Button { Content = "Đặt lại mật khẩu", Height = 32, IsDefault = true };
        _save.Click += Save_Click;

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = "Tên đăng nhập", Margin = new Thickness(0, 0, 0, 4) },
                _username,
                new TextBlock { Text = "Mã khôi phục (đã ghi khi thiết lập)", Margin = new Thickness(0, 0, 0, 4) },
                _recoveryKey,
                new TextBlock { Text = "Mật khẩu mới (ít nhất 12 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt)", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) },
                _newPassword,
                new TextBlock { Text = "Nhập lại mật khẩu mới", Margin = new Thickness(0, 0, 0, 4) },
                _confirm,
                _error,
                _save
            }
        };
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        _error.Text = string.Empty;
        if (_newPassword.Password != _confirm.Password)
        {
            _error.Text = "Mật khẩu nhập lại không khớp.";
            return;
        }

        _save.IsEnabled = false;
        try
        {
            var result = await _api.PostAsync("/api/auth/recover-admin", new
            {
                username = _username.Text.Trim(),
                recoveryKey = _recoveryKey.Text.Trim(),
                newPassword = _newPassword.Password
            });

            // Mã khôi phục cũ đã vô hiệu; hiện mã mới để người dùng ghi lại.
            var key = new RecoveryKeyWindow(result.Str("recoveryKey")) { Owner = this };
            key.ShowDialog();
            MessageBox.Show(this, "Đã đặt lại mật khẩu. Hãy đăng nhập bằng mật khẩu mới.", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            _error.Text = ex.Message;
        }
        finally
        {
            _save.IsEnabled = true;
        }
    }
}
