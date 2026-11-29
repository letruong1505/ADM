using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class LoginWindow : Window
{
    private readonly ApiClient _api;

    public LoginWindow(ApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    public bool MustChangePassword { get; private set; }

    /// <summary>Mật khẩu vừa nhập, dùng làm mật khẩu hiện tại khi buộc đổi mật khẩu.</summary>
    public string CurrentPassword { get; private set; } = string.Empty;

    /// <summary>Thông tin người dùng từ API: fullName, role, allBranches, branchIds.</summary>
    public JsonElement User { get; private set; }

    private void Forgot_Click(object sender, RoutedEventArgs e)
    {
        var window = new RecoverWindow(_api, UsernameBox.Text.Trim()) { Owner = this };
        window.ShowDialog();
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;
        LoginButton.IsEnabled = false;
        try
        {
            var password = PasswordBox.Password;
            var result = await _api.PostAsync("/api/auth/login", new
            {
                username = UsernameBox.Text.Trim(),
                password
            });

            _api.Token = result.Str("token");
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
