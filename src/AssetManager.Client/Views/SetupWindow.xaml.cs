using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class SetupWindow : Window
{
    private readonly ApiClient _api;

    public SetupWindow(ApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;
        if (PasswordBox.Password != ConfirmBox.Password)
        {
            ErrorText.Text = "Mật khẩu nhập lại không khớp.";
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            var result = await _api.PostAsync("/api/setup", new
            {
                fullName = FullNameBox.Text.Trim(),
                username = UsernameBox.Text.Trim(),
                email = EmailBox.Text.Trim(),
                password = PasswordBox.Password
            });

            var key = new RecoveryKeyWindow(result.Str("recoveryKey")) { Owner = this };
            key.ShowDialog();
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
