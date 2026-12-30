using AssetManager.Client.Services;
using AssetManager.Client.Views;

namespace AssetManager.Client;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Mọi cửa sổ dùng chung biểu tượng phần mềm trên thanh tiêu đề và thanh tác vụ.
        var icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/app-icon.png"));
        // Phông chữ Be Vietnam Pro (SIL OFL, nhúng trong phần mềm) cho mọi cửa sổ, thay cho Segoe UI mặc định.
        var appFont = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Be Vietnam Pro");
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) =>
            {
                if (sender is not Window w) return;
                if (w.Icon is null) w.Icon = icon;
                if (w.ReadLocalValue(Control.FontFamilyProperty) == DependencyProperty.UnsetValue)
                    w.FontFamily = appFont;
                if (w.ReadLocalValue(Control.BackgroundProperty) == DependencyProperty.UnsetValue)
                    w.Background = (System.Windows.Media.Brush)FindResource("PageBrush");
            }));

        // Có bản mới thì hỏi trước khi đăng nhập; không có mạng thì bỏ qua, không làm chậm việc mở phần mềm.
        if (await Updater.CheckAtStartupAsync())
        {
            Shutdown();
            return;
        }

        while (true)
        {
            var login = new LoginWindow();
            if (login.ShowDialog() != true)
                break;
            var api = login.Api;

            WarnIfServerOlder(login.ServerVersion);

            if (login.MustChangePassword)
            {
                var change = new ChangePasswordWindow(api, login.CurrentPassword);
                if (change.ShowDialog() != true)
                {
                    api.Token = null;
                    continue;
                }
                if (login.RememberPassword)
                    SavedLogin.UpdatePassword(login.ServerUrl, login.Username, change.NewPassword);
            }

            var main = new MainWindow(api, login.User, login.ServerVersion);
            main.ShowDialog();
            api.Token = null;
            if (!main.LoggedOut)
                break;
        }

        Shutdown();
    }

    /// <summary>Máy trạm đã cập nhật mà máy chủ chưa: nhắc cập nhật trên máy chủ.</summary>
    private static void WarnIfServerOlder(string serverVersion)
    {
        var server = UpdateManifest.ParseVersion(serverVersion);
        var mine = UpdateManifest.ParseVersion(Updater.CurrentVersion);
        if (server is null || mine is null || server >= mine) return;
        MessageBox.Show(
            $"Máy chủ đang chạy bản {serverVersion}, máy này đã lên bản {Updater.CurrentVersion}.\n\n" +
            "Hãy mở phần mềm trên máy chủ và cập nhật (mục Cài đặt → Kiểm tra cập nhật) để dùng đủ tính năng mới.",
            "Máy chủ chưa cập nhật", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
