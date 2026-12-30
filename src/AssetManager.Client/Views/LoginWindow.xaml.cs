using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Đăng nhập. Người dùng nhập thẳng IP (hoặc tên máy) và cổng của máy chủ ở đây, không phải sửa file cấu hình.
/// Kết nối được thì lưu lại cho lần sau.
/// </summary>
public partial class LoginWindow : Window
{
    private ApiClient? _api;
    private string? _apiUrl;

    public LoginWindow()
    {
        InitializeComponent();
        var saved = ConnectionSettings.Load();
        HostBox.Text = saved.Host;
        PortBox.Text = saved.Port.ToString(CultureInfo.InvariantCulture);
        VersionText.Text = "Phiên bản " + Updater.CurrentVersion;
        // Ghi nhớ mật khẩu: điền sẵn tên và mật khẩu đã lưu cho máy chủ này.
        if (SavedLogin.Load(saved.BaseUrl) is { } remembered)
        {
            UsernameBox.Text = remembered.Username;
            PasswordBox.Password = remembered.Password;
            RememberBox.IsChecked = remembered.Password.Length > 0;
        }
        Loaded += (_, _) => (string.IsNullOrEmpty(UsernameBox.Text) ? UsernameBox
            : string.IsNullOrEmpty(PasswordBox.Password) ? PasswordBox : (Control)LoginButton).Focus();
    }

    /// <summary>Kết nối tới máy chủ đã đăng nhập thành công.</summary>
    public ApiClient Api => _api ?? throw new InvalidOperationException("Chưa đăng nhập.");

    /// <summary>Phiên bản phần mềm máy chủ đang chạy (rỗng nếu máy chủ là bản cũ chưa báo phiên bản).</summary>
    public string ServerVersion { get; private set; } = string.Empty;

    public bool MustChangePassword { get; private set; }

    /// <summary>Người dùng tích "Ghi nhớ mật khẩu".</summary>
    public bool RememberPassword => RememberBox.IsChecked == true;

    /// <summary>Máy chủ (http://IP:cổng) đã đăng nhập, dùng làm khóa ghi nhớ mật khẩu.</summary>
    public string ServerUrl => _apiUrl ?? string.Empty;

    public string Username { get; private set; } = string.Empty;

    /// <summary>Mật khẩu vừa nhập, dùng làm mật khẩu hiện tại khi buộc đổi mật khẩu.</summary>
    public string CurrentPassword { get; private set; } = string.Empty;

    /// <summary>Thông tin người dùng từ API: fullName, role, allBranches, branchIds.</summary>
    public JsonElement User { get; private set; }

    /// <summary>Tạo kết nối theo ô Máy chủ/Cổng; báo lỗi ngay trên màn hình nếu nhập sai.</summary>
    private (ApiClient Api, ConnectionSettings Settings)? Connect()
    {
        var error = ConnectionSettings.Validate(HostBox.Text, PortBox.Text, out var settings);
        if (error is not null || settings is null)
        {
            ErrorText.Text = error ?? string.Empty;
            return null;
        }
        if (_api is null || _apiUrl != settings.BaseUrl)
        {
            _api = new ApiClient(settings.BaseUrl);
            _apiUrl = settings.BaseUrl;
        }
        return (_api, settings);
    }

    private void Forgot_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;
        if (Connect() is not { } c) return;
        var window = new RecoverWindow(c.Api, UsernameBox.Text.Trim()) { Owner = this };
        window.ShowDialog();
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;
        if (Connect() is not { } c) return;
        LoginButton.IsEnabled = false;
        try
        {
            JsonElement status;
            try
            {
                status = await c.Api.GetAsync("/api/setup/status");
            }
            catch (ApiException)
            {
                ErrorText.Text = $"Không kết nối được máy chủ {c.Settings.Host}, cổng {c.Settings.Port}. " +
                                 "Kiểm tra IP, cổng, mạng LAN và máy chủ đã bật. Trên chính máy chủ thì nhập localhost.";
                return;
            }
            c.Settings.Save();
            ServerVersion = status.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";

            if (!status.GetProperty("initialized").GetBoolean())
            {
                var setup = new SetupWindow(c.Api) { Owner = this };
                if (setup.ShowDialog() != true) return;
            }

            var password = PasswordBox.Password;
            var result = await c.Api.PostAsync("/api/auth/login", new
            {
                username = UsernameBox.Text.Trim(),
                password
            });

            c.Api.Token = result.Str("token");
            MustChangePassword = result.GetProperty("mustChangePassword").GetBoolean();
            CurrentPassword = password;
            Username = UsernameBox.Text.Trim();
            User = result.GetProperty("user").Clone();
            // Phải đổi mật khẩu thì chưa lưu mật khẩu này; lưu mật khẩu mới sau khi đổi xong.
            if (RememberPassword && !MustChangePassword)
                SavedLogin.Save(c.Settings.BaseUrl, Username, password);
            else if (RememberPassword)
                SavedLogin.Save(c.Settings.BaseUrl, Username, null);
            else
                SavedLogin.Forget(c.Settings.BaseUrl, Username);
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
        }
        finally
        {
            LoginButton.IsEnabled = true;
        }
    }
}
