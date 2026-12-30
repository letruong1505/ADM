using System.Globalization;
using System.Windows.Controls.Primitives;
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
        string RawStatus, string RawKind, decimal CostValue, DateOnly StartDate);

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
    private readonly TextBlock _opsOpen = new() { FontSize = 26, FontWeight = FontWeights.Bold };
    private readonly TextBlock _opsMonth = new() { FontSize = 26, FontWeight = FontWeights.Bold };
    private readonly TextBlock _opsCost = new() { FontSize = 26, FontWeight = FontWeights.Bold };
    private readonly TextBlock _opsSummary = new() { Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(0, 6, 0, 0) };
    private List<OperationRow> _opsRows = new();
    private TabItem? _opsTab;

    private static string OperationKind(string kind) => OperationKinds.FirstOrDefault(k => k.Value == kind)?.Text ?? kind;

    private static string OperationStatus(string status) => status == "Done" ? "Hoàn tất" : "Đang xử lý";

    private TabItem BuildOperationsTab()
    {
        var add = new Button { Content = "+ Ghi việc vận hành", Style = (Style)FindResource("AccentButton"), IsEnabled = Can("operations") };
        var done = new Button { Content = "Hoàn tất việc đang chọn", Style = (Style)FindResource("GreenButton"), IsEnabled = Can("operations") };
        add.Click += (_, _) => AddOperation(null);
        done.Click += (_, _) => CompleteOperation();
        _opsSearch.ToolTip = "Gõ hoặc quét mã thiết bị, tên, linh kiện, đơn vị sửa";
        _opsSearch.TextChanged += (_, _) => ApplyOperationFilter();
        _opsKind.ItemsSource = new[] { new Item<string>("", "Tất cả loại việc") }.Concat(OperationKinds).ToList();
        _opsKind.SelectedIndex = 0;
        _opsKind.SelectionChanged += (_, _) => ApplyOperationFilter();
        _opsStatus.ItemsSource = new[] { new Item<string>("", "Mọi trạng thái"), new Item<string>("InProgress", "Đang xử lý"), new Item<string>("Done", "Hoàn tất") };
        _opsStatus.SelectedIndex = 0;
        _opsStatus.SelectionChanged += (_, _) => ApplyOperationFilter();

        _opsGrid.Columns.Add(Col("Ngày", "Start", 90));
        _opsGrid.Columns.Add(Col("Mã thiết bị", "Code", 115));
        _opsGrid.Columns.Add(Col("Tên thiết bị", "Name", 190));
        _opsGrid.Columns.Add(Col("Chi nhánh", "Branch", 80));
        _opsGrid.Columns.Add(Col("Loại việc", "Kind", 120));
        _opsGrid.Columns.Add(StarCol("Nội dung", "Description"));
        _opsGrid.Columns.Add(Col("Linh kiện thay", "Parts", 150));
        _opsGrid.Columns.Add(Col("Đơn vị sửa", "Supplier", 150));
        _opsGrid.Columns.Add(Col("Chi phí", "Cost", 100));
        _opsGrid.Columns.Add(Col("Bảo hành", "Warranty", 80));
        _opsGrid.Columns.Add(StatusCol("Trạng thái", "Status", 110));
        _opsGrid.Columns.Add(Col("Ngày xong", "End", 90));
        _opsGrid.MouseDoubleClick += (_, _) => ShowOperationDetail();

        var tiles = new UniformGrid { Rows = 1, Columns = 3, Margin = new Thickness(0, 0, 0, 10) };
        tiles.Children.Add(Tile("Đang xử lý", _opsOpen));
        tiles.Children.Add(Tile("Việc trong tháng này", _opsMonth));
        tiles.Children.Add(Tile("Chi phí năm nay (đồng)", _opsCost));

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(new TextBlock { Text = "Quét mã / tìm:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        bar.Children.Add(_opsSearch);
        bar.Children.Add(_opsKind);
        bar.Children.Add(_opsStatus);
        bar.Children.Add(add);
        bar.Children.Add(done);

        var root = new DockPanel { Margin = new Thickness(8) };
        var hint = UiKit.Hint("Ghi lại mỗi lần sửa chữa, thay linh kiện, bảo dưỡng hay đổi mới thiết bị: ngày, nội dung, linh kiện, đơn vị sửa, chi phí, còn bảo hành hay không. "
            + "Mang thiết bị đi sửa thì tích \"Tạm ngừng dùng\": thiết bị chuyển sang Đang sửa đến khi bấm Hoàn tất. Ở mục Tài sản, chọn thiết bị rồi bấm \"Lịch sử vận hành\" để xem riêng thiết bị đó.");
        foreach (var e in new UIElement[] { hint, tiles, bar }) DockPanel.SetDock(e, Dock.Top);
        DockPanel.SetDock(_opsSummary, Dock.Bottom);
        foreach (var e in new UIElement[] { hint, tiles, bar, _opsSummary, _opsGrid }) root.Children.Add(e);

        // Nút trên mục Tài sản: ghi việc và xem lịch sử của thiết bị đang chọn.
        if (PrintLabelButton.Parent is Panel assetBar)
        {
            var history = new Button { Content = "Lịch sử vận hành" };
            history.Click += (_, _) => ShowAssetOperations();
            var log = new Button { Content = "Ghi sửa chữa", IsEnabled = Can("operations") };
            log.Click += (_, _) => AddOperation(AssetGrid.SelectedItem as AssetRow);
            assetBar.Children.Add(log);
            assetBar.Children.Add(history);
        }

        _opsTab = new TabItem { Header = "Vận hành", Tag = "\uE90F", Content = root };
        return _opsTab;
    }

    private static Border Tile(string label, TextBlock value)
    {
        value.Text = "0";
        return new Border
        {
            BorderBrush = (System.Windows.Media.Brush)Application.Current.FindResource("LineBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0),
            Child = new StackPanel { Children = { new TextBlock { Text = label, Foreground = System.Windows.Media.Brushes.Gray }, value } }
        };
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
                m.Str("status"), m.Str("kind"), cost, start);
        }).ToList();
        var today = DateOnly.FromDateTime(DateTime.Today);
        _opsOpen.Text = _opsRows.Count(r => r.RawStatus == "InProgress").ToString("N0", vi);
        _opsMonth.Text = _opsRows.Count(r => r.StartDate.Year == today.Year && r.StartDate.Month == today.Month).ToString("N0", vi);
        _opsCost.Text = _opsRows.Where(r => r.StartDate.Year == today.Year).Sum(r => r.CostValue).ToString("N0", vi);
        ApplyOperationFilter();
    }

    private void ApplyOperationFilter()
    {
        var q = _opsSearch.Text.Trim();
        var kind = (_opsKind.SelectedItem as Item<string>)?.Value ?? "";
        var status = (_opsStatus.SelectedItem as Item<string>)?.Value ?? "";
        var rows = _opsRows.Where(r =>
            (kind.Length == 0 || r.RawKind == kind) && (status.Length == 0 || r.RawStatus == status) &&
            (q.Length == 0 || r.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
             || r.Parts.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Supplier.Contains(q, StringComparison.OrdinalIgnoreCase)
             || r.Description.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        _opsGrid.ItemsSource = rows;
        _opsSummary.Text = $"{rows.Count} / {_opsRows.Count} việc · Chi phí các dòng đang lọc: {rows.Sum(r => r.CostValue).ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))} đồng";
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
        MessageBox.Show(this,
            $"{r.Kind} · {r.Code} - {r.Name}\n\nNgày: {r.Start}{(r.End.Length > 0 ? " → " + r.End : "")}\nNội dung: {r.Description}\n"
            + (r.Parts.Length > 0 ? $"Linh kiện thay: {r.Parts}\n" : "") + $"Đơn vị sửa: {r.Supplier}\nChi phí: {r.Cost} đồng{(r.Warranty == "Có" ? " (bảo hành)" : "")}\n"
            + $"Trạng thái: {r.Status}" + (r.Result.Length > 0 ? $"\nKết quả: {r.Result}" : ""),
            "Chi tiết việc vận hành");
    }

    private void AddOperation(AssetRow? preset)
    {
        if (_allAssets.Count == 0)
        {
            ShowError("Chưa có thiết bị nào.");
            return;
        }
        var dlg = UiKit.Dialog(this, "Ghi việc vận hành", 640);
        var assetBox = new ComboBox
        {
            IsEditable = true, IsTextSearchEnabled = true,
            ItemsSource = _allAssets.Select(a => new Item<Guid>(a.Id, $"{a.Code} - {a.Name} · {a.Branch}")).ToList()
        };
        if (preset is not null) UiKit.SelectValue(assetBox, preset.Id);
        var kind = new ComboBox { ItemsSource = OperationKinds, SelectedIndex = 0 };
        var start = new DatePicker { SelectedDate = DateTime.Today };
        var description = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 54, ToolTip = "Hỏng gì, làm gì" };
        var parts = new TextBox { ToolTip = "Ví dụ: củ loa bass 18 inch, quạt dàn lạnh" };
        var suppliers = new List<Item<Guid?>> { new(null, "(Tự làm, không qua đơn vị ngoài)") };
        suppliers.AddRange(_suppliers.Select(s => new Item<Guid?>(s.Value, s.Text)));
        var supplier = new ComboBox { ItemsSource = suppliers, SelectedIndex = 0 };
        var cost = new TextBox { Text = "0" };
        var warranty = new CheckBox { Content = "Còn bảo hành (không mất phí hoặc được hoàn)" };
        var invoice = new TextBox();
        var replacement = new TextBox { ToolTip = "Đổi mới: mã thiết bị mới thay vào, nếu đã thêm ở mục Tài sản", IsEnabled = false };
        var outOfService = new CheckBox { Content = "Tạm ngừng dùng thiết bị (mang đi sửa): chuyển sang Đang sửa đến khi hoàn tất" };
        kind.SelectionChanged += (_, _) =>
        {
            var k = (kind.SelectedItem as Item<string>)?.Value;
            replacement.IsEnabled = k == "Renewal";
            outOfService.IsChecked = k == "Repair";
        };
        outOfService.IsChecked = true;
        var error = UiKit.Error();
        var ok = UiKit.Button("Lưu", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        ok.Click += async (_, _) =>
        {
            try
            {
                var assetId = (assetBox.SelectedItem as Item<Guid>)?.Value
                    ?? _allAssets.FirstOrDefault(a => assetBox.Text.Trim().StartsWith(a.Code, StringComparison.OrdinalIgnoreCase)
                                                     && a.Code.Length > 0)?.Id;
                if (assetId is null) throw new ApiException("Chọn thiết bị (gõ hoặc quét mã rồi chọn trong danh sách).");
                if (start.SelectedDate is not DateTime d) throw new ApiException("Chọn ngày.");
                if (!decimal.TryParse(cost.Text.Replace(".", "").Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var money))
                    throw new ApiException("Chi phí nhập số, ví dụ 1500000.");
                await _api.PostAsync("/api/maintenance", new
                {
                    assetId, kind = (kind.SelectedItem as Item<string>)!.Value, startDate = DateOnly.FromDateTime(d),
                    description = description.Text.Trim(), parts = parts.Text.Trim(), cost = money,
                    supplierId = (supplier.SelectedItem as Item<Guid?>)?.Value, underWarranty = warranty.IsChecked == true,
                    invoiceNumber = invoice.Text.Trim(), replacementCode = replacement.Text.Trim(), outOfService = outOfService.IsChecked == true
                });
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Form(("Thiết bị", assetBox), ("Loại việc", kind), ("Ngày bắt đầu", start), ("Nội dung", description),
                    ("Linh kiện thay", parts), ("Đơn vị sửa", supplier), ("Chi phí (đồng)", cost), ("", warranty),
                    ("Số hóa đơn", invoice), ("Mã thiết bị thay thế", replacement), ("", outOfService)),
                error, UiKit.Buttons(ok, cancel)
            }
        };
        if (dlg.ShowDialog() == true) _ = ReloadOperationsAndAssetsAsync();
    }

    private void CompleteOperation()
    {
        if (_opsGrid.SelectedItem is not OperationRow row)
        {
            ShowError("Chọn một việc đang xử lý.");
            return;
        }
        if (row.RawStatus == "Done")
        {
            ShowError("Việc này đã hoàn tất.");
            return;
        }
        var dlg = UiKit.Dialog(this, $"Hoàn tất: {row.Kind} {row.Code}", 520);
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
