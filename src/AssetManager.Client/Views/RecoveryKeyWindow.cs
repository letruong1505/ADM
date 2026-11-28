namespace AssetManager.Client.Views;

/// <summary>Hiện mã khôi phục một lần. Người dùng phải xác nhận đã ghi lại mới được đóng.</summary>
public sealed class RecoveryKeyWindow : Window
{
    public RecoveryKeyWindow(string recoveryKey)
    {
        Title = "Mã khôi phục";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var confirm = new CheckBox
        {
            Content = new TextBlock { Text = "Tôi đã ghi lại mã này ở nơi an toàn. Mã chỉ hiện một lần.", TextWrapping = TextWrapping.Wrap },
            Margin = new Thickness(0, 0, 0, 12)
        };
        var button = new Button
        {
            Content = "Tiếp tục",
            Height = 32,
            IsEnabled = false,
            Padding = new Thickness(12, 4, 12, 4)
        };
        confirm.Checked += (_, _) => button.IsEnabled = true;
        confirm.Unchecked += (_, _) => button.IsEnabled = false;
        button.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = "Mã khôi phục tài khoản kế toán", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) },
                new TextBlock { Text = "Dùng mã này để đặt lại mật khẩu khi quên. Không gửi qua email hay tin nhắn.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) },
                new TextBox { Text = recoveryKey, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 16, Margin = new Thickness(0, 0, 0, 12) },
                confirm,
                button
            }
        };
    }
}
