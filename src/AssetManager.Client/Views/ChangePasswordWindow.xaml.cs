using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class ChangePasswordWindow : Window
{
    private readonly ApiClient _api;
    private readonly string _currentPassword;

    /// <summary>Mật khẩu mới đã đổi thành công.</summary>
    public string NewPassword { get; private set; } = string.Empty;

    public ChangePasswordWindow(ApiClient api, string currentPassword)
    {
        InitializeComponent();
        _api = api;
        _currentPassword = currentPassword;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;
        if (NewBox.Password != ConfirmBox.Password)
        {
            ErrorText.Text = "Mật khẩu nhập lại không khớp.";
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            var result = await _api.PostAsync("/api/auth/change-password", new
            {
                currentPassword = _currentPassword,
                newPassword = NewBox.Password
            });
            // Tài khoản mặc định admin nhận mã khôi phục ở lần đổi mật khẩu đầu tiên: hiện một lần.
            if (result.ValueKind == JsonValueKind.Object &&
                result.TryGetProperty("recoveryKey", out var key) && key.ValueKind == JsonValueKind.String)
                new RecoveryKeyWindow(key.GetString()!) { Owner = this }.ShowDialog();
            NewPassword = NewBox.Password;
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }
}
