using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace AssetManager.Client.Services;

/// <summary>
/// Cập nhật online: đọc latest-adm.json trên máy chủ cập nhật của Nam Linh (Cloudflare R2), kiểm tra chữ ký,
/// tải bộ cập nhật, kiểm tra SHA-256 rồi chạy với quyền quản trị. Bộ cập nhật giữ nguyên kiểu cài
/// (máy chủ hoặc máy trạm) và dữ liệu, cài xong tự mở lại phần mềm.
/// </summary>
public static class Updater
{
    public const string FeedUrl = "https://pub-ccfe83f2b7834443814836e1985185b3.r2.dev/adm/latest-adm.json";

    /// <summary>Khóa công khai kiểm tra bản cập nhật (cùng khóa ký cập nhật của Digital Shop).</summary>
    public const string PublicKey = "0eE4Fe+t2pDrJ52nY5A97y78AUMEGJtijFi8pSEBC3Y=";

    public static string CurrentVersion => typeof(Updater).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Hỏi máy chủ cập nhật. Trả về bản mới (đã kiểm chữ ký) hoặc null; error là lý do khi không kiểm tra được.</summary>
    public static async Task<(UpdateManifest? Newer, string? Error)> CheckAsync(TimeSpan timeout)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            var json = await Http.GetStringAsync(FeedUrl + "?t=" + DateTime.UtcNow.Ticks, cts.Token);
            var m = UpdateManifest.Parse(json);
            if (m.Verify(PublicKey) is { } bad) return (null, bad);
            return (m.IsNewerThan(CurrentVersion) ? m : null, null);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return (null, "Chưa có bản cập nhật nào được phát hành.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return (null, "Không kết nối được máy chủ cập nhật. Kiểm tra internet rồi thử lại.");
        }
        catch (JsonException)
        {
            return (null, "Tệp cập nhật trên máy chủ không đọc được.");
        }
    }

    /// <summary>Kiểm tra lúc mở phần mềm: chỉ hỏi khi có bản mới, im lặng khi không có mạng. True nếu đã chạy bộ cập nhật (phần mềm cần thoát).</summary>
    public static async Task<bool> CheckAtStartupAsync()
    {
        var (newer, _) = await CheckAsync(TimeSpan.FromSeconds(6));
        return newer is not null && Offer(null, newer);
    }

    /// <summary>Nút "Kiểm tra cập nhật": luôn báo kết quả.</summary>
    public static async Task<bool> CheckManuallyAsync(Window owner)
    {
        var (newer, error) = await CheckAsync(TimeSpan.FromSeconds(20));
        if (error is not null)
        {
            MessageBox.Show(owner, error, "Cập nhật", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        if (newer is null)
        {
            MessageBox.Show(owner, $"Máy này đang dùng bản mới nhất ({CurrentVersion}).", "Cập nhật", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        return Offer(owner, newer);
    }

    private static bool Offer(Window? owner, UpdateManifest m)
    {
        var notes = string.IsNullOrWhiteSpace(m.Notes) ? "" : $"\n\n{m.Notes.Trim()}";
        var text = $"Có bản mới {m.Version} (máy này đang dùng {CurrentVersion}).{notes}\n\n" +
                   $"Cập nhật ngay? Tải khoảng {m.Size / 1048576.0:0} MB, Windows sẽ hỏi quyền quản trị. Dữ liệu tài sản được giữ nguyên.";
        var answer = owner is null
            ? MessageBox.Show(text, "Cập nhật phần mềm", MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner, text, "Cập nhật phần mềm", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return false;

        var dialog = new DownloadWindow(m) { Owner = owner };
        if (dialog.ShowDialog() != true || dialog.FilePath is null) return false;
        try
        {
            Process.Start(new ProcessStartInfo(dialog.FilePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS"
            });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show("Chưa cập nhật vì Windows chưa được cấp quyền quản trị. Mở lại phần mềm để thử lại.", "Cập nhật",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
    }

    /// <summary>Cửa sổ tải bộ cập nhật, có thanh tiến độ và nút Hủy.</summary>
    private sealed class DownloadWindow : Window
    {
        private readonly UpdateManifest _m;
        private readonly ProgressBar _bar = new() { Height = 18, Maximum = 100 };
        private readonly TextBlock _text = new() { Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        private readonly CancellationTokenSource _cts = new();

        public string? FilePath { get; private set; }

        public DownloadWindow(UpdateManifest m)
        {
            _m = m;
            Title = "Tải bản cập nhật";
            Width = 420;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var cancel = new Button { Content = "Hủy", Width = 90, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            cancel.Click += (_, _) => { _cts.Cancel(); DialogResult = false; };
            _text.Text = $"Đang tải bản {m.Version}…";
            Content = new StackPanel { Margin = new Thickness(20), Children = { _text, _bar, cancel } };
            Loaded += async (_, _) => await RunAsync();
            Closed += (_, _) => _cts.Cancel();
        }

        private async Task RunAsync()
        {
            var dir = Path.Combine(Path.GetTempPath(), "AssetManager-CapNhat");
            var path = Path.Combine(dir, $"AssetManager-CapNhat-{_m.Version}.exe");
            try
            {
                Directory.CreateDirectory(dir);
                using (var response = await Http.GetAsync(_m.Url, HttpCompletionOption.ResponseHeadersRead, _cts.Token))
                {
                    response.EnsureSuccessStatusCode();
                    await using var input = await response.Content.ReadAsStreamAsync(_cts.Token);
                    await using var output = File.Create(path);
                    var buffer = new byte[81920];
                    long done = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer, _cts.Token)) > 0)
                    {
                        done += read;
                        if (done > _m.Size) throw new InvalidDataException();
                        await output.WriteAsync(buffer.AsMemory(0, read), _cts.Token);
                        _bar.Value = done * 100.0 / _m.Size;
                        _text.Text = $"Đang tải bản {_m.Version}: {done / 1048576.0:0} / {_m.Size / 1048576.0:0} MB";
                    }
                }
                _text.Text = "Đang kiểm tra tệp tải về…";
                var error = await Task.Run(() => _m.CheckFile(path));
                if (error is not null)
                {
                    TryDelete(path);
                    MessageBox.Show(this, error, "Cập nhật", MessageBoxButton.OK, MessageBoxImage.Warning);
                    DialogResult = false;
                    return;
                }
                FilePath = path;
                DialogResult = true;
            }
            catch (OperationCanceledException)
            {
                TryDelete(path);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                TryDelete(path);
                MessageBox.Show(this, "Tải bản cập nhật không thành công. Kiểm tra internet rồi thử lại.", "Cập nhật", MessageBoxButton.OK, MessageBoxImage.Warning);
                if (IsLoaded) DialogResult = false;
            }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
