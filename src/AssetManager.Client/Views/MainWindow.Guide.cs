using System.Windows.Documents;
using System.Windows.Media;
using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>Mục Hướng dẫn sử dụng (sau Thông tin bản quyền): các bước dùng từng mục, đọc ngay trong phần mềm.</summary>
public partial class MainWindow
{
    private static readonly (string Title, string[] Lines)[] GuideSections =
    {
        ("Bắt đầu", new[]
        {
            "Mục Đơn vị: thêm chi nhánh (chọn tỉnh có sẵn hoặc bấm + để tạo tỉnh), rồi thêm tầng và phòng cho từng chi nhánh.",
            "Mục Tài sản: bấm \"+ Thêm tài sản\", nhập tên, nhóm, chi nhánh, tầng/phòng, nguyên giá, thời gian khấu hao, bảo hành. Mã để trống thì phần mềm tự đánh.",
            "Bấm \"In tem mã vạch\" để in tem dán lên thiết bị. Ô \"Quét mã / tìm\" nhận súng quét mã vạch USB.",
        }),
        ("Tìm tài sản", new[]
        {
            "Gõ mã, tên, serial hoặc phòng vào ô \"Quét mã / tìm\". Gõ có dấu hay không dấu đều được.",
            "Phần mềm hiểu tên gọi khác của cùng thiết bị: gõ \"máy lạnh\" ra cả \"điều hòa\", \"tivi\" ra \"TV\", \"micro\" ra \"mic\".",
        }),
        ("Vận hành: phiếu sửa chữa", new[]
        {
            "Bấm \"+ Tạo phiếu sửa chữa\" (ở mục Vận hành, hoặc chọn thiết bị ở mục Tài sản). Gõ tên thiết bị rồi bấm chọn trong danh sách.",
            "Ghi người báo hỏng, tình trạng hỏng, nội dung chi tiết, linh kiện thay, đơn vị sửa, chi phí. Số phiếu SC-năm-số do phần mềm tự đánh.",
            "Mang thiết bị đi sửa thì tích \"Tạm ngừng dùng\": thiết bị chuyển sang Đang sửa. Sửa xong chọn phiếu, bấm \"Hoàn tất phiếu đang chọn\".",
            "Bấm \"In phiếu\" để in khổ A4 có chỗ ký. Ở mục Tài sản, bấm \"Lịch sử vận hành\" để xem mọi lần sửa của một thiết bị.",
        }),
        ("Điều chuyển giữa chi nhánh", new[]
        {
            "Mục Điều chuyển: bấm \"+ Tạo phiếu\", chọn chi nhánh đi và đến, quét mã hoặc chọn thiết bị cho vào phiếu.",
            "Phiếu đi qua các bước Gửi duyệt, Xuất kho, Đã đến, Hoàn tất. Bên nhận quét mã để xác nhận đã nhận từng thiết bị.",
        }),
        ("Điều chuyển nội bộ", new[]
        {
            "Dùng khi chuyển thiết bị giữa các tầng/phòng trong cùng một chi nhánh.",
            "Lập phiếu, chọn thiết bị, bấm \"Thông báo điều chuyển\": thiết bị đổi phòng ngay và kế toán của chi nhánh nhận thông báo. In phiếu thông báo để ký.",
        }),
        ("Nhà cung cấp, Cảnh báo, Thông báo", new[]
        {
            "Mục Nhà cung cấp: lưu tên, mã số thuế, người liên hệ, điện thoại, Zalo, email để chọn khi thêm tài sản hoặc tạo phiếu sửa chữa.",
            "Mục Cảnh báo: thiết bị sắp hết khấu hao, sắp hết bảo hành, phiếu chuyển quá hạn. Ngưỡng cảnh báo đặt ở mục Cài đặt.",
            "Mục Thông báo: các thông báo điều chuyển và việc cần làm gửi tới tài khoản của anh chị.",
        }),
        ("Tài khoản và quyền", new[]
        {
            "Mục Tài khoản (kế toán trưởng): cấp tài khoản cho kế toán khác theo tỉnh hoặc chi nhánh, đặt mật khẩu tạm (ít nhất 8 ký tự).",
            "Tích quyền thao tác: tài sản, điều chuyển chi nhánh, điều chuyển nội bộ, nhà cung cấp, vận hành. Không tích ô nào là chỉ xem.",
            "Màn đăng nhập có ô \"Ghi nhớ mật khẩu trên máy này\". Máy dùng chung nhiều người thì không nên tích.",
        }),
        ("Quên mật khẩu", new[]
        {
            "Kế toán trưởng vào mục Cài đặt, phần Email gửi mã OTP: nhập hộp thư gửi mã, bấm Lưu rồi \"Gửi thử tới email của tôi\".",
            "Mỗi tài khoản cần có email (mục Tài khoản, bấm Phân quyền). Người quên mật khẩu bấm \"Quên mật khẩu?\" ở màn đăng nhập và nhập mã 6 số trong email.",
        }),
        ("Cài đặt và cập nhật", new[]
        {
            "Mục Cài đặt: kiểm tra cập nhật, ngưỡng cảnh báo, email gửi mã OTP.",
            "Phần mềm tự kiểm tra bản mới mỗi lần mở. Cập nhật máy chủ trước, sau đó các máy trạm. Dữ liệu tài sản được giữ nguyên.",
        }),
        ("Bản quyền", new[]
        {
            "Dùng thử 15 ngày. Mục Thông tin bản quyền có mã máy chủ và nút \"Mở trang mua bản quyền\".",
            "Mua xong, máy chủ tự kích hoạt trong vòng 2 giờ, hoặc bấm \"Kiểm tra bản quyền online\".",
        }),
        ("Hỗ trợ", new[]
        {
            "Zalo 0968.646.853, email hotro@namlinh.com.vn, từ 8:00 đến 18:00.",
        }),
    };

    private readonly Border _guideHost = new();
    private TabItem? _guideTab;
    private bool _guideText;

    /// <summary>Mục Hướng dẫn sử dụng: mặc định là hướng dẫn 3D (mô hình quán, từng bước có hoạt cảnh), có nút chuyển sang bản chữ.</summary>
    private TabItem BuildGuideTab()
    {
        var show3d = new Button { Content = "Hướng dẫn 3D", Style = (Style)FindResource("AccentButton") };
        var showText = new Button { Content = "Bản chữ" };
        show3d.Click += (_, _) => { _guideText = false; show3d.Style = (Style)FindResource("AccentButton"); showText.ClearValue(StyleProperty); _ = ShowGuideAsync(); };
        showText.Click += (_, _) => { _guideText = true; showText.Style = (Style)FindResource("AccentButton"); show3d.ClearValue(StyleProperty); _ = ShowGuideAsync(); };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(show3d);
        bar.Children.Add(showText);
        var root = new DockPanel { Margin = new Thickness(4) };
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(_guideHost);
        _guideTab = new TabItem { Header = "Hướng dẫn sử dụng", Tag = "\uE897", Content = root };

        // Trình xem 3D (WebView2) chỉ tạo khi mở mục này và đóng khi rời mục, để không tốn máy lúc không xem.
        Tabs.SelectionChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
            if (ReferenceEquals(Tabs.SelectedItem, _guideTab)) _ = ShowGuideAsync();
            else CloseGuideViewer();
        };
        return _guideTab;
    }

    private void CloseGuideViewer()
    {
        if (_guideHost.Child is Microsoft.Web.WebView2.Wpf.WebView2 web)
        {
            _guideHost.Child = null;
            web.Dispose();
        }
    }

    private async Task ShowGuideAsync()
    {
        CloseGuideViewer();
        if (_guideText)
        {
            _guideHost.Child = BuildGuideText(null);
            return;
        }
        var web = new Microsoft.Web.WebView2.Wpf.WebView2();
        _guideHost.Child = web;
        try
        {
            var dataDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AssetManager", "WebView2");
            var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, dataDir);
            await web.EnsureCoreWebView2Async(env);
            if (!ReferenceEquals(_guideHost.Child, web)) return;
            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            var page = new Uri(Guide3DFile()).AbsoluteUri;
            // Chỉ cho mở đúng trang hướng dẫn, không đi ra Internet hay mở cửa sổ mới.
            core.NavigationStarting += (_, a) => { if (!a.Uri.StartsWith(page, StringComparison.OrdinalIgnoreCase)) a.Cancel = true; };
            core.NewWindowRequested += (_, a) => a.Handled = true;
            core.Navigate(page);
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_guideHost.Child, web)) web.Dispose();
            _guideHost.Child = BuildGuideText("Máy này chưa mở được hướng dẫn 3D (" + ex.GetType().Name + "). Cần Microsoft Edge WebView2 Runtime, thường có sẵn trên Windows 10, 11. Dưới đây là bản chữ.");
        }
    }

    /// <summary>Ghép trang hướng dẫn 3D (kèm thư viện three.js) từ tài nguyên trong phần mềm, ghi ra thư mục của người dùng; chạy không cần Internet.</summary>
    private static string Guide3DFile()
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AssetManager", "huong-dan-3d");
        System.IO.Directory.CreateDirectory(dir);
        var file = System.IO.Path.Combine(dir, $"huong-dan-{Updater.CurrentVersion}.html");
        if (!System.IO.File.Exists(file))
        {
            var html = ReadResource("AssetManager.Guide3D.guide.html");
            var three = ReadResource("AssetManager.Guide3D.three.min.js");
            System.IO.File.WriteAllText(file, html.Replace("<!--THREE-->", "<script>" + three + "</script>"), new System.Text.UTF8Encoding(false));
        }
        return file;
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream(name)
            ?? throw new System.IO.FileNotFoundException("Thiếu tài nguyên " + name);
        using var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static UIElement BuildGuideText(string? note)
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"), FontSize = 14, PagePadding = new Thickness(8, 4, 8, 16),
            Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)), TextAlignment = TextAlignment.Left,
            ColumnWidth = double.PositiveInfinity
        };
        var sea = new SolidColorBrush(Color.FromRgb(0x0C, 0x3B, 0x5E));
        if (note is not null)
            doc.Blocks.Add(new Paragraph(new Run(note)) { Foreground = Brushes.Firebrick, Margin = new Thickness(0, 0, 0, 12) });
        for (var i = 0; i < GuideSections.Length; i++)
        {
            var (title, lines) = GuideSections[i];
            doc.Blocks.Add(new Paragraph(new Run($"{i + 1}. {title}"))
            {
                FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = sea, Margin = new Thickness(0, i == 0 ? 0 : 14, 0, 4)
            });
            var list = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0), Padding = new Thickness(22, 0, 0, 0) };
            foreach (var line in lines)
                list.ListItems.Add(new ListItem(new Paragraph(new Run(line)) { Margin = new Thickness(0, 2, 0, 2), LineHeight = 22 }));
            doc.Blocks.Add(list);
        }
        return new FlowDocumentScrollViewer
        {
            Document = doc, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsToolBarVisible = false, MaxWidth = 1000,
            HorizontalAlignment = HorizontalAlignment.Left
        };
    }
}
