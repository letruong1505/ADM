using System.Windows.Documents;
using System.Windows.Media;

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

    private TabItem BuildGuideTab()
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"), FontSize = 14, PagePadding = new Thickness(8, 4, 8, 16),
            Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)), TextAlignment = TextAlignment.Left,
            ColumnWidth = double.PositiveInfinity
        };
        var sea = new SolidColorBrush(Color.FromRgb(0x0C, 0x3B, 0x5E));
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
        var viewer = new FlowDocumentScrollViewer
        {
            Document = doc, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsToolBarVisible = false, MaxWidth = 1000,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        return new TabItem { Header = "Hướng dẫn sử dụng", Tag = "\uE897", Content = viewer };
    }
}
