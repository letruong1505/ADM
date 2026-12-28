using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Quên mật khẩu. Cách 1 (mặc định): nhận mã OTP 6 số qua email của tài khoản, kế toán trưởng đã thêm email và cài hộp thư gửi mã.
/// Cách 2: kế toán dùng mã khôi phục đã ghi khi thiết lập; mã mới được hiện một lần sau khi đặt lại.
/// </summary>
public sealed class RecoverWindow : Window
{
    private readonly ApiClient _api;
    private readonly RadioButton _byOtp = new() { Content = "Nhận mã OTP qua email", GroupName = "way", IsChecked = true, Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _byKey = new() { Content = "Dùng mã khôi phục (kế toán)", GroupName = "way" };
    private readonly TextBox _username;
    private readonly Button _send = new() { Content = "Gửi mã OTP", Margin = new Thickness(8, 0, 0, 0), MinWidth = 110 };
    private readonly TextBlock _sentInfo = new() { Foreground = System.Windows.Media.Brushes.SeaGreen, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _otpPanel;
    private readonly StackPanel _keyPanel;
    private readonly TextBox _otp = new() { Margin = new Thickness(0, 0, 0, 8), FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 18, MaxLength = 7, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _recoveryKey = new() { Margin = new Thickness(0, 0, 0, 8), FontFamily = new System.Windows.Media.FontFamily("Consolas") };
    private readonly PasswordBox _newPassword = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly PasswordBox _confirm = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _error = new() { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Button _save = new() { Content = "Đặt lại mật khẩu", Height = 34, IsDefault = true, Margin = new Thickness(0) };

    public RecoverWindow(ApiClient api, string username)
    {
        _api = api;
        Title = "Quên mật khẩu";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _username = new TextBox { Text = username };
        _send.Click += Send_Click;
        _save.Click += Save_Click;

        var userRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_send, Dock.Right);
        userRow.Children.Add(_send);
        userRow.Children.Add(_username);

        _otpPanel = new StackPanel
        {
            Children =
            {
                _sentInfo,
                new TextBlock { Text = "Mã OTP 6 số trong email (hiệu lực 10 phút)", Margin = new Thickness(0, 0, 0, 4) },
                _otp
            }
        };
        _keyPanel = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            Children =
            {
                new TextBlock { Text = "Mã khôi phục (đã ghi khi thiết lập)", Margin = new Thickness(0, 0, 0, 4) },
                _recoveryKey
            }
        };
        _byOtp.Checked += (_, _) => Sync();
        _byKey.Checked += (_, _) => Sync();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12), Children = { _byOtp, _byKey } },
                new TextBlock { Text = "Tên đăng nhập", Margin = new Thickness(0, 0, 0, 4) },
                userRow,
                _otpPanel,
                _keyPanel,
                new TextBlock { Text = "Mật khẩu mới (ít nhất 12 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt)", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) },
                _newPassword,
                new TextBlock { Text = "Nhập lại mật khẩu mới", Margin = new Thickness(0, 0, 0, 4) },
                _confirm,
                _error,
                _save,
                new TextBlock
                {
                    Text = "Chưa nhận được email: xem cả thư mục Spam. Tài khoản chưa có email thì nhờ kế toán trưởng thêm email hoặc đặt mật khẩu tạm.",
                    Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
                }
            }
        };
        Sync();
    }

    private void Sync()
    {
        var otp = _byOtp.IsChecked == true;
        _otpPanel.Visibility = otp ? Visibility.Visible : Visibility.Collapsed;
        _keyPanel.Visibility = otp ? Visibility.Collapsed : Visibility.Visible;
        _send.Visibility = otp ? Visibility.Visible : Visibility.Collapsed;
        _error.Text = string.Empty;
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        _error.Text = string.Empty;
        _sentInfo.Text = string.Empty;
        if (_username.Text.Trim().Length == 0)
        {
            _error.Text = "Nhập tên đăng nhập trước khi gửi mã.";
            return;
        }
        _send.IsEnabled = false;
        try
        {
            var r = await _api.PostAsync("/api/auth/otp/request", new { username = _username.Text.Trim() });
            _sentInfo.Text = $"Đã gửi mã tới {r.Str("sentTo")}. Mở email để lấy mã.";
            _otp.Focus();
        }
        catch (ApiException ex)
        {
            _error.Text = ex.Message;
        }
        finally
        {
            _send.IsEnabled = true;
        }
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
            if (_byOtp.IsChecked == true)
            {
                await _api.PostAsync("/api/auth/otp/reset", new
                {
                    username = _username.Text.Trim(),
                    code = _otp.Text.Trim(),
                    newPassword = _newPassword.Password
                });
            }
            else
            {
                var result = await _api.PostAsync("/api/auth/recover-admin", new
                {
                    username = _username.Text.Trim(),
                    recoveryKey = _recoveryKey.Text.Trim(),
                    newPassword = _newPassword.Password
                });
                // Mã khôi phục cũ đã vô hiệu; hiện mã mới để người dùng ghi lại.
                new RecoveryKeyWindow(result.Str("recoveryKey")) { Owner = this }.ShowDialog();
            }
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
