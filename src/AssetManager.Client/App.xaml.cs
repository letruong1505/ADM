using System.IO;
using AssetManager.Client.Services;
using AssetManager.Client.Views;

namespace AssetManager.Client;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var api = new ApiClient(ReadServerAddress());
        try
        {
            var status = await api.GetAsync("/api/setup/status");
            if (!status.GetProperty("initialized").GetBoolean())
            {
                var setup = new SetupWindow(api);
                if (setup.ShowDialog() != true)
                {
                    Shutdown();
                    return;
                }
            }
        }
        catch (ApiException ex)
        {
            MessageBox.Show(ex.Message, "Không kết nối được máy chủ", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        while (true)
        {
            var login = new LoginWindow(api);
            if (login.ShowDialog() != true)
                break;

            if (login.MustChangePassword)
            {
                var change = new ChangePasswordWindow(api, login.CurrentPassword);
                if (change.ShowDialog() != true)
                {
                    api.Token = null;
                    continue;
                }
            }

            var main = new MainWindow(api, login.User);
            main.ShowDialog();
            api.Token = null;
            if (!main.LoggedOut)
                break;
        }

        Shutdown();
    }

    /// <summary>Địa chỉ máy chủ LAN, ví dụ http://192.168.1.10:5000, đặt trong appsettings.json cạnh file exe.</summary>
    private static string ReadServerAddress()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(path))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("ServerAddress", out var value) &&
                value.GetString() is { Length: > 0 } address)
                return address;
        }
        return "http://localhost:5000";
    }
}
