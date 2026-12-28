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
        Loaded += (_, _) => (string.IsNullOrEmpty(UsernameBox.Text) ? UsernameBox : (Control)PasswordBox).Focus();
    }

    /// <summary>Kết nối tới máy chủ đã đăng nhập thành công.</summary>
    public ApiClient Api => _api ?? throw new InvalidOperationException("Chưa đăng nhập.");

    /// <summary>Phiên bản phần mềm máy chủ đang chạy (rỗng nếu máy chủ là bản cũ chưa báo phiên bản).</summary>
    public string ServerVersion { get; private set; } = string.Empty;

    public bool MustChangePassword { get; private set; }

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
            User = result.GetProperty("user").Clone();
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
