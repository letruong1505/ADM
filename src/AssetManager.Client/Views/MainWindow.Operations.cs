using System.Globalization;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Mục Vận hành (dưới Tài sản): sổ sửa chữa, thay linh kiện, bảo dưỡng định kỳ và đổi mới thiết bị.
/// Mỗi việc ghi ngày, nội dung, linh kiện, đơn vị sửa, chi phí, bảo hành; mang đi sửa thì thiết bị tạm chuyển "Đang sửa".
/// </summary>
public partial class MainWindow
{
    private sealed record OperationRow(Guid Id, Guid AssetId, string Start, string Code, string Name, string Branch, string Kind,
        string Description, string Parts, string Supplier, string Cost, string Warranty, string Status, string End, string Result,
        string RawStatus, string RawKind, decimal CostValue, DateOnly StartDate,
        string Number = "", string ReportedBy = "", string Detail = "", string Invoice = "", bool OutOfService = false);

    private static readonly Item<string>[] OperationKinds =
    {
        new("Repair", "Sửa chữa"), new("PartReplacement", "Thay linh kiện"),
        new("Maintenance", "Bảo dưỡng định kỳ"), new("Renewal", "Đổi mới thiết bị")
    };

    private readonly DataGrid _opsGrid = new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, CanUserAddRows = false
    };

    private readonly TextBox _opsSearch = new() { Width = 220, Margin = new Thickness(0, 0, 12, 0) };
    private readonly ComboBox _opsKind = new() { Width = 170, Margin = new Thickness(0, 0, 8, 0) };
    private readonly ComboBox _opsStatus = new() { Width = 140, Margin = new Thickness(0, 0, 12, 0) };
    private readonly TextBlock _opsOpen = new() { FontSize = 28, FontWeight = FontWeights.Bold };
    private readonly TextBlock _opsStopped = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _opsMonth = new() { FontSize = 28, FontWeight = FontWeights.Bold };
    private readonly TextBlock _opsMonthCost = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _opsYear = new() { FontSize = 28, FontWeight = FontWeights.Bold };
    private readonly TextBlock _opsCost = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _opsSummary = new() { Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(0, 6, 0, 0) };
    private List<OperationRow> _opsRows = new();
    private TabItem? _opsTab;

    private static string OperationKind(string kind) => OperationKinds.FirstOrDefault(k => k.Value == kind)?.Text ?? kind;

    private static string OperationStatus(string status) => status == "Done" ? "Hoàn tất" : "Đang xử lý";

    private TabItem BuildOperationsTab()
    {
        var add = new Button { Content = "+ Tạo phiếu sửa chữa", Style = (Style)FindResource("AccentButton"), IsEnabled = Can("operations") };
        var print = new Button { Content = "In phiếu" };
        var done = new Button { Content = "Hoàn tất phiếu đang chọn", Style = (Style)FindResource("GreenButton"), IsEnabled = Can("operations") };
        add.Click += (_, _) => AddOperation(null);
        print.Click += (_, _) => PrintOperation(_opsGrid.SelectedItem as OperationRow);
        done.Click += (_, _) => CompleteOperation();
        _opsSearch.ToolTip = "Gõ tên (có dấu hoặc không, ví dụ: may lanh), số phiếu, mã thiết bị, linh kiện, đơn vị sửa";
        _opsSearch.TextChanged += (_, _) => ApplyOperationFilter();
        _opsKind.ItemsSource = new[] { new Item<string>("", "Tất cả loại việc") }.Concat(OperationKinds).ToList();
        _opsKind.SelectedIndex = 0;
        _opsKind.SelectionChanged += (_, _) => ApplyOperationFilter();
        _opsStatus.ItemsSource = new[] { new Item<string>("", "Mọi trạng thái"), new Item<string>("InProgress", "Đang xử lý"), new Item<string>("Done", "Hoàn tất") };
        _opsStatus.SelectedIndex = 0;
        _opsStatus.SelectionChanged += (_, _) => ApplyOperationFilter();

        _opsGrid.Columns.Add(Col("Số phiếu", "Number", 110));
        _opsGrid.Columns.Add(Col("Ngày", "Start", 90));
        _opsGrid.Columns.Add(Col("Mã thiết bị", "Code", 115));
        _opsGrid.Columns.Add(Col("Tên thiết bị", "Name", 190));
        _opsGrid.Columns.Add(Col("Chi nhánh", "Branch", 80));
        _opsGrid.Columns.Add(Col("Loại việc", "Kind", 120));
        _opsGrid.Columns.Add(StarCol("Tình trạng hỏng", "Description"));
        _opsGrid.Columns.Add(Col("Linh kiện thay", "Parts", 150));
        _opsGrid.Columns.Add(Col("Đơn vị sửa", "Supplier", 150));
        _opsGrid.Columns.Add(Col("Chi phí", "Cost", 100));
        _opsGrid.Columns.Add(Col("Bảo hành", "Warranty", 80));
        _opsGrid.Columns.Add(StatusCol("Trạng thái", "Status", 110));
        _opsGrid.Columns.Add(Col("Ngày xong", "End", 90));
        _opsGrid.MouseDoubleClick += (_, _) => ShowOperationDetail();

        var tiles = new UniformGrid { Rows = 1, Columns = 3, Margin = new Thickness(0, 0, 0, 10) };
        tiles.Children.Add(Tile("#C77A0A", "Phiếu đang xử lý", _opsOpen, "Thiết bị tạm ngừng dùng", _opsStopped));
        tiles.Children.Add(Tile("#0B5FA8", "Phiếu tháng này", _opsMonth, "Chi phí tháng (đồng)", _opsMonthCost));
        var yearTile = Tile("#15803D", "Phiếu năm nay", _opsYear, "Chi phí năm (đồng)", _opsCost);
        yearTile.Margin = new Thickness(0);
        tiles.Children.Add(yearTile);

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(new TextBlock { Text = "Quét mã / tìm:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        bar.Children.Add(_opsSearch);
        bar.Children.Add(_opsKind);
        bar.Children.Add(_opsStatus);
        bar.Children.Add(add);
        bar.Children.Add(print);
        bar.Children.Add(done);

        var root = new DockPanel { Margin = new Thickness(8) };
        var hint = UiKit.Hint("Mỗi lần sửa chữa, thay linh kiện, bảo dưỡng hay đổi mới thiết bị thì tạo một phiếu: người báo hỏng, tình trạng, nội dung chi tiết, linh kiện, đơn vị sửa, chi phí. "
            + "Bấm \"In phiếu\" để in khổ A4 lấy chữ ký. Mang thiết bị đi sửa thì tích \"Tạm ngừng dùng\": thiết bị chuyển sang Đang sửa đến khi bấm Hoàn tất. "
            + "Ở mục Tài sản, chọn thiết bị rồi bấm \"Lịch sử vận hành\" để xem riêng thiết bị đó.");
        foreach (var e in new UIElement[] { hint, tiles, bar }) DockPanel.SetDock(e, Dock.Top);
        DockPanel.SetDock(_opsSummary, Dock.Bottom);
        foreach (var e in new UIElement[] { hint, tiles, bar, _opsSummary, _opsGrid }) root.Children.Add(e);

        // Nút trên mục Tài sản: ghi việc và xem lịch sử của thiết bị đang chọn.
        if (PrintLabelButton.Parent is Panel assetBar)
        {
            var history = new Button { Content = "Lịch sử vận hành" };
            history.Click += (_, _) => ShowAssetOperations();
            var log = new Button { Content = "Tạo phiếu sửa chữa", IsEnabled = Can("operations") };
            log.Click += (_, _) => AddOperation(AssetGrid.SelectedItem as AssetRow);
            assetBar.Children.Add(log);
            assetBar.Children.Add(history);
        }

        _opsTab = new TabItem { Header = "Vận hành", Tag = "\uE90F", Content = root };
        return _opsTab;
    }

    /// <summary>Ô số liệu chia đôi: số chính bên trái, vạch ngăn, số phụ bên phải.</summary>
    private static Border Tile(string dot, string label, TextBlock value, string subLabel, TextBlock subValue)
    {
        value.Text = "0";
        subValue.Text = "0";
        subValue.Margin = new Thickness(0, 6, 0, 0);
        subValue.TextTrimming = TextTrimming.CharacterEllipsis;
        var muted = (Brush)Application.Current.FindResource("MutedBrush");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 8, Height = 8, Fill = (Brush)new BrushConverter().ConvertFromString(dot)!, Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        head.Children.Add(new TextBlock { Text = label, Foreground = muted });
        var left = new StackPanel { Children = { head, value } };
        var line = new Border { Width = 1, Background = (Brush)Application.Current.FindResource("LineBrush"), Margin = new Thickness(12, 2, 12, 2) };
        var right = new StackPanel { Children = { new TextBlock { Text = subLabel, Foreground = muted, TextTrimming = TextTrimming.CharacterEllipsis }, subValue } };
        Grid.SetColumn(line, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(line);
        grid.Children.Add(right);
        return new Border { Style = (Style)Application.Current.FindResource("TileCard"), Child = grid };
    }

    private async Task LoadOperationsAsync()
    {
        var items = await _api.GetAsync("/api/maintenance");
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        _opsRows = items.EnumerateArray().Select(m =>
        {
            var cost = m.TryGetProperty("cost", out var c) && c.TryGetDecimal(out var d) ? d : 0m;
            var supplier = m.GuidOrNull("supplierId") is { } sid ? _suppliers.FirstOrDefault(s => s.Value == sid)?.Text ?? "" : "Tự làm";
            var start = m.DateOrNull("startDate") ?? DateOnly.FromDateTime(DateTime.Today);
            return new OperationRow(m.GetGuid("id"), m.GetGuid("assetId"), Labels.Date(start), m.Str("assetCode"), m.Str("assetName"),
                BranchCode(m.GuidOrNull("branchId")), OperationKind(m.Str("kind")), m.Str("description"), m.Str("parts"), supplier,
                cost.ToString("N0", vi), m.TryGetProperty("underWarranty", out var w) && w.ValueKind == JsonValueKind.True ? "Có" : "",
                OperationStatus(m.Str("status")), Labels.Date(m.DateOrNull("endDate")), m.Str("result"),
                m.Str("status"), m.Str("kind"), cost, start,
                m.Str("number"), m.Str("reportedBy"), m.Str("detail"), m.Str("invoiceNumber"),
                m.TryGetProperty("outOfService", out var o) && o.ValueKind == JsonValueKind.True);
        }).ToList();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var open = _opsRows.Where(r => r.RawStatus == "InProgress").ToList();
        var month = _opsRows.Where(r => r.StartDate.Year == today.Year && r.StartDate.Month == today.Month).ToList();
        var year = _opsRows.Where(r => r.StartDate.Year == today.Year).ToList();
        _opsOpen.Text = open.Count.ToString("N0", vi);
        _opsStopped.Text = open.Where(r => r.OutOfService).Select(r => r.AssetId).Distinct().Count().ToString("N0", vi);
        _opsMonth.Text = month.Count.ToString("N0", vi);
        _opsMonthCost.Text = month.Sum(r => r.CostValue).ToString("N0", vi);
        _opsYear.Text = year.Count.ToString("N0", vi);
        _opsCost.Text = year.Sum(r => r.CostValue).ToString("N0", vi);
        ApplyOperationFilter();
    }

    private void ApplyOperationFilter()
    {
        var q = _opsSearch.Text.Trim();
        var kind = (_opsKind.SelectedItem as Item<string>)?.Value ?? "";
        var status = (_opsStatus.SelectedItem as Item<string>)?.Value ?? "";
        var rows = _opsRows.Where(r =>
            (kind.Length == 0 || r.RawKind == kind) && (status.Length == 0 || r.RawStatus == status) &&
            TextSearch.Matches(q, r.Number, r.Code, r.Name, r.Parts, r.Supplier, r.Description, r.Detail, r.ReportedBy)).ToList();
        _opsGrid.ItemsSource = rows;
        _opsSummary.Text = $"{rows.Count} / {_opsRows.Count} phiếu · Chi phí các dòng đang lọc: {rows.Sum(r => r.CostValue).ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))} đồng";
    }

    private void ShowAssetOperations()
    {
        if (AssetGrid.SelectedItem is not AssetRow row)
        {
            ShowError("Chọn một thiết bị ở bảng Tài sản.");
            return;
        }
        _opsKind.SelectedIndex = 0;
        _opsStatus.SelectedIndex = 0;
        _opsSearch.Text = row.Code;
        if (_opsTab is not null) Tabs.SelectedItem = _opsTab;
    }

    private void ShowOperationDetail()
    {
        if (_opsGrid.SelectedItem is not OperationRow r) return;
        var number = r.Number.Length > 0 ? $"Phiếu {r.Number} · " : "";
        var text = $"{number}{r.Kind} · {r.Code} - {r.Name}\n\nNgày: {r.Start}{(r.End.Length > 0 ? " → " + r.End : "")}\n"
            + (r.ReportedBy.Length > 0 ? $"Người báo hỏng: {r.ReportedBy}\n" : "")
            + $"Tình trạng hỏng: {r.Description}\n"
            + (r.Detail.Length > 0 ? $"\nNội dung chi tiết:\n{r.Detail}\n\n" : "")
            + (r.Parts.Length > 0 ? $"Linh kiện thay: {r.Parts}\n" : "") + $"Đơn vị sửa: {r.Supplier}\nChi phí: {r.Cost} đồng{(r.Warranty == "Có" ? " (bảo hành)" : "")}\n"
            + (r.Invoice.Length > 0 ? $"Số hóa đơn: {r.Invoice}\n" : "")
            + $"Trạng thái: {r.Status}" + (r.Result.Length > 0 ? $"\nKết quả: {r.Result}" : "");
        if (MessageBox.Show(this, text + "\n\nIn phiếu này?", "Chi tiết phiếu", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            PrintOperation(r);
    }

    /// <summary>Ô tìm thiết bị theo tên (không dấu, "máy lạnh" ra cả "điều hòa") kèm danh sách kết quả để chọn.</summary>
    private (StackPanel Panel, ListBox List) AssetPicker(AssetRow? preset)
    {
        var search = new TextBox { ToolTip = "Gõ tên thiết bị (ví dụ: máy lạnh, loa, micro), mã hoặc phòng; quét mã vạch cũng được" };
        var list = new ListBox
        {
            Height = 150, Margin = new Thickness(0, 6, 0, 0), BorderBrush = (Brush)FindResource("LineBrush"),
            DisplayMemberPath = nameof(Item<Guid>.Text)
        };
        var count = new TextBlock { Foreground = Brushes.Gray, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };
        void Refresh()
        {
            var keep = (list.SelectedItem as Item<Guid>)?.Value;
            var rows = _allAssets.Where(a => TextSearch.Matches(search.Text, a.Code, a.Name, a.Location, a.Serial, a.Category, a.Branch)).ToList();
            var items = rows.Take(200).Select(a => new Item<Guid>(a.Id,
                $"{a.Code} · {a.Name} · {a.Branch}{(a.Location.Length > 0 ? " · " + a.Location : "")}")).ToList();
            list.ItemsSource = items;
            var again = items.FirstOrDefault(i => i.Value == keep) ?? (items.Count == 1 ? items[0] : null);
            if (again is not null) list.SelectedItem = again;
            count.Text = rows.Count == 0 ? "Không có thiết bị nào khớp." : $"{rows.Count} thiết bị khớp, bấm chọn một dòng.";
        }
        search.TextChanged += (_, _) => Refresh();
        search.KeyDown += (_, e) =>
        {
            // Súng mã vạch gửi Enter: chọn ngay thiết bị đúng mã.
            if (e.Key != System.Windows.Input.Key.Enter) return;
            var hit = (list.ItemsSource as List<Item<Guid>>)?.FirstOrDefault(i => i.Text.StartsWith(search.Text.Trim() + " ", StringComparison.OrdinalIgnoreCase));
            if (hit is not null) list.SelectedItem = hit;
            e.Handled = true;
        };
        if (preset is not null) search.Text = preset.Code;
        Refresh();
        if (preset is not null) list.SelectedItem = (list.ItemsSource as List<Item<Guid>>)?.FirstOrDefault(i => i.Value == preset.Id);
        return (new StackPanel { Children = { search, list, count } }, list);
    }

    private void AddOperation(AssetRow? preset)
    {
        if (_allAssets.Count == 0)
        {
            ShowError("Chưa có thiết bị nào.");
            return;
        }
        var dlg = UiKit.Dialog(this, "Phiếu sửa chữa", 1040);
        var (assetPanel, assetList) = AssetPicker(preset);
        var kind = new ComboBox { ItemsSource = OperationKinds, SelectedIndex = 0 };
        var start = new DatePicker { SelectedDate = DateTime.Today };
        var reportedBy = new TextBox { ToolTip = "Ví dụ: Tuấn - quản lý ca, Lan - lễ tân" };
        var description = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 50, ToolTip = "Ngắn gọn: hỏng gì. Ví dụ: không lạnh, chảy nước" };
        var detail = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "Ghi chi tiết: hiện tượng, thời điểm, nguyên nhân kiểm tra được, phương án sửa, việc đã làm"
        };
        var parts = new TextBox { ToolTip = "Ví dụ: củ loa bass 18 inch, quạt dàn lạnh" };
        var suppliers = new List<Item<Guid?>> { new(null, "(Tự làm, không qua đơn vị ngoài)") };
        suppliers.AddRange(_suppliers.Select(s => new Item<Guid?>(s.Value, s.Text)));
        var supplier = new ComboBox { ItemsSource = suppliers, SelectedIndex = 0 };
        var cost = new TextBox { Text = "0" };
        var warranty = new CheckBox { Content = "Còn bảo hành (không mất phí hoặc được hoàn)" };
        var invoice = new TextBox();
        var replacement = new TextBox { ToolTip = "Đổi mới: mã thiết bị mới thay vào, nếu đã thêm ở mục Tài sản", IsEnabled = false };
        var outOfService = new CheckBox { Content = "Tạm ngừng dùng thiết bị (mang đi sửa): chuyển sang Đang sửa đến khi hoàn tất" };
        var printAfter = new CheckBox { Content = "In phiếu sau khi lưu", IsChecked = true };
        foreach (var c in new[] { warranty, outOfService, printAfter })
            c.Content = new TextBlock { Text = (string)c.Content, TextWrapping = TextWrapping.Wrap };
        kind.SelectionChanged += (_, _) =>
        {
            var k = (kind.SelectedItem as Item<string>)?.Value;
            replacement.IsEnabled = k == "Renewal";
            outOfService.IsChecked = k == "Repair";
        };
        outOfService.IsChecked = true;
        var error = UiKit.Error();
        var ok = UiKit.Button("Lưu phiếu", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        Guid? savedId = null;
        ok.Click += async (_, _) =>
        {
            try
            {
                var assetId = (assetList.SelectedItem as Item<Guid>)?.Value;
                if (assetId is null) throw new ApiException("Chọn thiết bị: gõ tên hoặc mã rồi bấm chọn một dòng trong danh sách.");
                if (start.SelectedDate is not DateTime d) throw new ApiException("Chọn ngày.");
                if (!decimal.TryParse(cost.Text.Replace(".", "").Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var money))
                    throw new ApiException("Chi phí nhập số, ví dụ 1500000.");
                var saved = await _api.PostAsync("/api/maintenance", new
                {
                    assetId, kind = (kind.SelectedItem as Item<string>)!.Value, startDate = DateOnly.FromDateTime(d),
                    description = description.Text.Trim(), parts = parts.Text.Trim(), cost = money,
                    supplierId = (supplier.SelectedItem as Item<Guid?>)?.Value, underWarranty = warranty.IsChecked == true,
                    invoiceNumber = invoice.Text.Trim(), replacementCode = replacement.Text.Trim(), outOfService = outOfService.IsChecked == true,
                    reportedBy = reportedBy.Text.Trim(), detail = detail.Text.Trim()
                });
                savedId = saved.ValueKind == JsonValueKind.Object ? saved.GuidOrNull("id") : null;
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };

        // Hai cột: bên trái thiết bị và nội dung hỏng, bên phải sửa ở đâu, chi phí.
        var leftForm = UiKit.Form(("Thiết bị", assetPanel), ("Loại việc", kind), ("Ngày báo hỏng", start), ("Người báo hỏng", reportedBy),
            ("Tình trạng hỏng", description), ("Nội dung chi tiết", detail));
        var rightForm = UiKit.Form(("Linh kiện thay", parts), ("Đơn vị sửa", supplier), ("Chi phí dự kiến (đồng)", cost), ("", warranty),
            ("Số hóa đơn", invoice), ("Mã thiết bị thay thế", replacement), ("", outOfService), ("", printAfter));
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(rightForm, 2);
        columns.Children.Add(leftForm);
        columns.Children.Add(rightForm);
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Hint("Số phiếu (SC-năm-số) do phần mềm tự đánh khi lưu."),
                columns, error, UiKit.Buttons(ok, cancel)
            }
        };
        if (dlg.ShowDialog() == true) _ = ReloadOperationsAfterSaveAsync(printAfter.IsChecked == true ? savedId : null);
    }

    private async Task ReloadOperationsAfterSaveAsync(Guid? printId)
    {
        await ReloadOperationsAndAssetsAsync();
        if (printId is { } id && _opsRows.FirstOrDefault(r => r.Id == id) is { } row)
            PrintOperation(row);
    }

    /// <summary>In phiếu sửa chữa khổ A4: thông tin thiết bị, tình trạng, nội dung chi tiết, chi phí, kết quả và chữ ký.</summary>
    private void PrintOperation(OperationRow? row)
    {
        if (row is null)
        {
            ShowError("Chọn một phiếu trong bảng.");
            return;
        }
        var asset = _allAssets.FirstOrDefault(a => a.Id == row.AssetId);
        var company = _license.ValueKind == JsonValueKind.Object ? _license.Str("customer") : string.Empty;
        try
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            var doc = RepairTicketDocument.Build(company, row, asset, UserText.Text, dialog.PrintableAreaWidth);
            dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, $"Phiếu sửa chữa {row.Number}");
        }
        catch (Exception ex)
        {
            ShowError("Không in được phiếu: " + ex.Message);
        }
    }

    private static class RepairTicketDocument
    {
        public static FlowDocument Build(string company, OperationRow r, AssetRow? asset, string printedBy, double width)
        {
            var doc = new FlowDocument
            {
                PagePadding = new Thickness(56, 48, 56, 48), ColumnWidth = double.PositiveInfinity, PageWidth = width,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5
            };
            if (company.Length > 0)
                doc.Blocks.Add(new Paragraph(new Run(company.ToUpperInvariant())) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0) });
            doc.Blocks.Add(new Paragraph(new Run($"Chi nhánh: {asset?.Branch ?? r.Branch}")) { Margin = new Thickness(0, 0, 0, 12) });
            var title = r.RawKind switch
            {
                "PartReplacement" => "PHIẾU SỬA CHỮA - THAY LINH KIỆN",
                "Maintenance" => "PHIẾU BẢO DƯỠNG THIẾT BỊ",
                "Renewal" => "PHIẾU ĐỔI MỚI THIẾT BỊ",
                _ => "PHIẾU SỬA CHỮA THIẾT BỊ"
            };
            doc.Blocks.Add(new Paragraph(new Run(title)) { FontSize = 17, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 2) });
            doc.Blocks.Add(new Paragraph(new Run($"Số: {(r.Number.Length > 0 ? r.Number : "........")}   ·   Ngày: {r.Start}"))
            {
                TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 14)
            });

            doc.Blocks.Add(Heading("1. Thiết bị"));
            doc.Blocks.Add(Pairs(("Mã tài sản", r.Code), ("Tên thiết bị", r.Name), ("Tầng/phòng", asset?.Location ?? ""), ("Serial", asset?.Serial ?? ""),
                ("Hết bảo hành", asset?.WarrantyEnd ?? "")));
            doc.Blocks.Add(Heading("2. Báo hỏng"));
            doc.Blocks.Add(Pairs(("Người báo hỏng", r.ReportedBy), ("Loại việc", r.Kind), ("Tình trạng hỏng", r.Description)));
            doc.Blocks.Add(Heading("3. Nội dung chi tiết"));
            doc.Blocks.Add(Box(r.Detail.Length > 0 ? r.Detail : "\n\n\n"));
            doc.Blocks.Add(Heading("4. Sửa chữa"));
            doc.Blocks.Add(Pairs(("Linh kiện thay", r.Parts), ("Đơn vị sửa", r.Supplier), ("Chi phí", $"{r.Cost} đồng{(r.Warranty == "Có" ? " (còn bảo hành)" : "")}"),
                ("Số hóa đơn", r.Invoice), ("Ngày xong", r.End.Length > 0 ? r.End : "....../....../.........."), ("Kết quả", r.Result.Length > 0 ? r.Result : "")));
            doc.Blocks.Add(new Paragraph { Margin = new Thickness(0, 10, 0, 0) });

            var sign = new Table { CellSpacing = 0 };
            for (var i = 0; i < 4; i++) sign.Columns.Add(new TableColumn());
            var sg = new TableRowGroup();
            sg.Rows.Add(SignRow(FontWeights.SemiBold, "Người báo hỏng", "Kỹ thuật / đơn vị sửa", "Quản lý chi nhánh", "Kế toán"));
            sg.Rows.Add(SignRow(FontWeights.Normal, "(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)"));
            sg.Rows.Add(SignRow(FontWeights.Normal, "\n\n\n" + r.ReportedBy, "\n\n\n", "\n\n\n", "\n\n\n" + printedBy.Split('·')[0].Trim()));
            sign.RowGroups.Add(sg);
            doc.Blocks.Add(sign);
            return doc;
        }

        private static Paragraph Heading(string text) =>
            new(new Run(text)) { FontWeight = FontWeights.Bold, FontSize = 13.5, Margin = new Thickness(0, 10, 0, 4) };

        private static Table Pairs(params (string Label, string Value)[] rows)
        {
            var table = new Table { CellSpacing = 0, BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5) };
            table.Columns.Add(new TableColumn { Width = new GridLength(150) });
            table.Columns.Add(new TableColumn());
            var g = new TableRowGroup();
            foreach (var (label, value) in rows)
            {
                var tr = new TableRow();
                tr.Cells.Add(new TableCell(new Paragraph(new Run(label)) { Margin = new Thickness(5, 3, 5, 3) })
                {
                    BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5), FontWeight = FontWeights.SemiBold,
                    Background = new SolidColorBrush(Color.FromRgb(0xE6, 0xF3, 0xFB))
                });
                tr.Cells.Add(new TableCell(new Paragraph(new Run(value)) { Margin = new Thickness(5, 3, 5, 3) })
                {
                    BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5)
                });
                g.Rows.Add(tr);
            }
            table.RowGroups.Add(g);
            return table;
        }

        private static Section Box(string text) => new(new Paragraph(new Run(text)) { Margin = new Thickness(6, 4, 6, 4) })
        {
            BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5), Margin = new Thickness(0)
        };

        private static TableRow SignRow(FontWeight weight, params string[] cells)
        {
            var tr = new TableRow();
            foreach (var c in cells)
                tr.Cells.Add(new TableCell(new Paragraph(new Run(c)) { TextAlignment = TextAlignment.Center, Margin = new Thickness(0) }) { FontWeight = weight });
            return tr;
        }
    }

    private void CompleteOperation()
    {
        if (_opsGrid.SelectedItem is not OperationRow row)
        {
            ShowError("Chọn một phiếu đang xử lý.");
            return;
        }
        if (row.RawStatus == "Done")
        {
            ShowError("Phiếu này đã hoàn tất.");
            return;
        }
        var dlg = UiKit.Dialog(this, $"Hoàn tất phiếu {row.Number} · {row.Kind} {row.Code}", 560);
        var end = new DatePicker { SelectedDate = DateTime.Today };
        var result = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 54, ToolTip = "Đã làm gì, tình trạng sau sửa" };
        var cost = new TextBox { Text = row.CostValue.ToString("0", CultureInfo.InvariantCulture) };
        var error = UiKit.Error();
        var ok = UiKit.Button("Hoàn tất", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        ok.Click += async (_, _) =>
        {
            try
            {
                if (end.SelectedDate is not DateTime d) throw new ApiException("Chọn ngày xong.");
                if (!decimal.TryParse(cost.Text.Replace(".", "").Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var money))
                    throw new ApiException("Chi phí nhập số, ví dụ 1500000.");
                await _api.PostAsync($"/api/maintenance/{row.Id}/complete", new { endDate = DateOnly.FromDateTime(d), result = result.Text.Trim(), cost = money });
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Form(("Ngày xong", end), ("Kết quả", result), ("Chi phí cuối (đồng)", cost)),
                UiKit.Hint("Thiết bị đang tạm ngừng dùng sẽ trở lại trạng thái trước khi mang đi sửa."),
                error, UiKit.Buttons(ok, cancel)
            }
        };
        if (dlg.ShowDialog() == true) _ = ReloadOperationsAndAssetsAsync();
    }

    private async Task ReloadOperationsAndAssetsAsync()
    {
        try
        {
            await LoadAssetsAsync();
            await LoadOperationsAsync();
        }
        catch (ApiException ex) { ShowError(ex.Message); }
    }
}
