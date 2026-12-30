using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class MainWindow : Window
{
    private readonly ApiClient _api;
    private readonly bool _isAccountant;
    private readonly bool _isAdmin;
    private readonly HashSet<string> _perms;
    private Dictionary<Guid, string> _branchCodes = new();
    private OrgData _org = OrgData.Empty;
    private List<Item<Guid>> _suppliers = new();
    private List<Item<string>> _categories = new();
    private List<AssetRow> _allAssets = new();

    private readonly string _serverVersion;
    private string _myEmail;
    private readonly Guid _myId;

    public MainWindow(ApiClient api, JsonElement user, string serverVersion = "")
    {
        InitializeComponent();
        _api = api;
        _serverVersion = serverVersion;

        var role = user.Str("role");
        _isAccountant = role == "Accountant";
        _isAdmin = _isAccountant && user.TryGetProperty("allBranches", out var all) && all.ValueKind == JsonValueKind.True;
        _myEmail = user.Str("email");
        _myId = user.TryGetProperty("id", out var myId) && myId.TryGetGuid(out var g) ? g : Guid.Empty;
        UserText.Text = $"{user.Str("fullName")} · {(_isAdmin ? "Kế toán trưởng" : Labels.Role(role))}";

        // Quyền thao tác kế toán trưởng chọn khi tạo tài khoản. Máy chủ bản cũ không gửi quyền: kế toán được đủ quyền.
        _perms = user.TryGetProperty("permissions", out var perms) && perms.ValueKind == JsonValueKind.Array
            ? perms.EnumerateArray().Select(p => p.GetString() ?? string.Empty).ToHashSet()
            : (_isAccountant ? new HashSet<string> { "assets", "transfers", "internal", "suppliers", "operations" } : new HashSet<string>());

        // Ẩn bớt nút theo quyền; API vẫn kiểm tra lại độc lập.
        NewAssetButton.IsEnabled = Can("assets");
        EditAssetButton.IsEnabled = Can("assets");
        PlaceAssetButton.IsEnabled = Can("assets");
        PrintLabelButton.IsEnabled = Can("assets");
        AddToTransferButton.IsEnabled = Can("transfers") || Can("internal");
        NewTransferButton.IsEnabled = Can("transfers");
        TransferScanBox.IsEnabled = Can("transfers");
        foreach (var button in TransferActions.Children.OfType<Button>())
            button.IsEnabled = Can("transfers");
        foreach (var button in LineActions.Children.OfType<Button>())
            button.IsEnabled = Can("transfers");

        BuildExtraTabs();
        Loaded += async (_, _) =>
        {
            await ReloadAllAsync();
            await ShowAlertsOnStartAsync();
            await RemindEmailSetupAsync();
        };
    }

    private bool Can(string permission) => _perms.Contains(permission);

    /// <summary>True khi người dùng bấm Đăng xuất; khi đó vòng lặp đăng nhập quay lại màn hình đăng nhập.</summary>
    public bool LoggedOut { get; private set; }

    private async Task ReloadAllAsync()
    {
        try
        {
            var branches = await _api.GetAsync("/api/branches");
            _branchCodes = branches.EnumerateArray().ToDictionary(b => b.GetGuid("id"), b => b.Str("code"));
            _org = OrgData.Parse(await _api.GetAsync("/api/org"));
            _suppliers = (await _api.GetAsync("/api/suppliers")).EnumerateArray()
                .Select(s => new Item<Guid>(s.GetGuid("id"), s.Str("name"))).ToList();
            _categories = (await _api.GetAsync("/api/asset-categories")).EnumerateArray()
                .Select(c => new Item<string>(c.Str("code"), $"{c.Str("code")} - {c.Str("name")}")).ToList();
            await LoadAssetsAsync();
            await LoadTransfersAsync();
            await LoadInternalAsync();
            await LoadNotesAsync();
            await ReloadExtraTabsAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private string BranchCode(Guid? id) =>
        id is { } value && _branchCodes.TryGetValue(value, out var code) ? code : string.Empty;

    private async Task LoadAssetsAsync()
    {
        var items = await _api.GetAsync("/api/assets");
        _allAssets = items.EnumerateArray().Select(a => new AssetRow(
            a.GetGuid("id"),
            a.Str("code"),
            a.Str("name"),
            BranchCode(a.GuidOrNull("currentBranchId")),
            Labels.AssetStatus(a.Str("status")),
            Money(a, "cost"),
            a.Str("category"),
            _org.LocationPath(a.GuidOrNull("departmentId")),
            a.Str("serialNumber"),
            Labels.Date(a.DateOrNull("warrantyEnd")),
            Labels.Date(a.DateOrNull("depreciationEnd")),
            Money(a, "netBookValue"),
            a.Str("accountingKind") == "Tool" ? "CCDC" : "TSCĐ",
            a.TryGetProperty("quantity", out var q) && q.TryGetInt32(out var qty) ? qty : 1,
            a.GetGuid("currentBranchId"),
            a.GuidOrNull("departmentId")))
            .ToList();
        ApplyAssetFilter();
    }

    private static string Money(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.TryGetDecimal(out var d) ? d.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) : string.Empty;

    private void ApplyAssetFilter()
    {
        var q = ScanBox.Text.Trim();
        // Tìm không dấu, theo mã, tên, nhóm, loại, serial, phòng; "máy lạnh" ra cả "điều hòa".
        var rows = string.IsNullOrEmpty(q)
            ? _allAssets
            : _allAssets.Where(r => TextSearch.Matches(q, r.Code, r.Name, r.Serial, r.Location, r.Category, r.Kind, r.Branch)).ToList();
        AssetGrid.ItemsSource = rows;
        AssetSummary.Text = $"{rows.Count} / {_allAssets.Count} thiết bị";
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        var inUse = _allAssets.Where(a => a.Status == Labels.AssetStatus("InUse")).ToList();
        var stock = _allAssets.Where(a => a.Status == Labels.AssetStatus("InStock")).ToList();
        TileTotal.Text = _allAssets.Count.ToString("N0", vi);
        TileTotalValue.Text = _allAssets.Sum(a => ParseMoney(a.Cost)).ToString("N0", vi);
        TileInUse.Text = inUse.Count.ToString("N0", vi);
        TileInUseValue.Text = inUse.Sum(a => ParseMoney(a.NetBookValue)).ToString("N0", vi);
        TileStock.Text = stock.Count.ToString("N0", vi);
        TileStockValue.Text = stock.Sum(a => ParseMoney(a.NetBookValue)).ToString("N0", vi);
        TileMoving.Text = _allAssets.Count(a => a.Status == Labels.AssetStatus("InTransit")).ToString("N0", vi);
        TileRepair.Text = _allAssets.Count(a => a.Status == Labels.AssetStatus("Repair")).ToString("N0", vi);
    }

    /// <summary>Đọc lại số tiền đã định dạng kiểu Việt Nam (1.500.000).</summary>
    private static decimal ParseMoney(string text) =>
        decimal.TryParse(text.Replace(".", "").Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    private async Task LoadTransfersAsync()
    {
        var selected = (TransferGrid.SelectedItem as TransferRow)?.Id;
        var items = await _api.GetAsync("/api/transfers");
        // Phiếu nội bộ có mục riêng "Điều chuyển nội bộ".
        var rows = items.EnumerateArray().Where(t => t.Str("kind") != "Internal").Select(t => new TransferRow(
            t.GetGuid("id"),
            t.Str("number"),
            Labels.TransferKind(t.Str("kind")),
            Labels.TransferStatus(t.Str("status")),
            BranchCode(t.GuidOrNull("fromBranchId")),
            BranchCode(t.GuidOrNull("toBranchId")),
            t.Str("reason"),
            t.Str("effectiveDate")))
            .ToList();
        TransferGrid.ItemsSource = rows;

        var keep = rows.FirstOrDefault(r => r.Id == selected);
        if (keep is not null)
            TransferGrid.SelectedItem = keep;
        else
            LineGrid.ItemsSource = null;
    }

    private async Task LoadLinesAsync(Guid transferId)
    {
        var detail = await _api.GetAsync($"/api/transfers/{transferId}");
        LineGrid.ItemsSource = detail.GetProperty("lines").EnumerateArray().Select(l => new LineRow(
            l.GetGuid("assetId"),
            l.Str("assetCode"),
            Labels.LineResult(l.Str("result")),
            l.Str("note")))
            .ToList();
    }

    private async Task LoadNotesAsync()
    {
        var items = await _api.GetAsync("/api/notifications");
        NoteGrid.ItemsSource = items.EnumerateArray().Select(n =>
        {
            var read = n.TryGetProperty("readAtUtc", out var r) && r.ValueKind == JsonValueKind.String;
            return new NoteRow(
                n.GetGuid("id"),
                Labels.LocalTime(n.Str("createdAtUtc")),
                n.Str("message"),
                read ? "Đã đọc" : "Chưa đọc",
                read);
        }).ToList();
    }

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "Có lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);

    private static bool Confirm(Window owner, string message) =>
        MessageBox.Show(owner, message, "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ReloadAllAsync();

    private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _api.PostAsync("/api/auth/logout");
        }
        catch (ApiException)
        {
            // Phiên hết hạn hoặc mất mạng: vẫn đóng màn hình. Phiên tự hết sau 15 phút không dùng.
        }
        LoggedOut = true;
        Close();
    }

    private async void NewAsset_Click(object sender, RoutedEventArgs e)
    {
        if (_org.Branches.Count == 0)
        {
            ShowError("Chưa có chi nhánh nào trong phạm vi của bạn. Vào tab Đơn vị để thêm chi nhánh trước.");
            return;
        }
        var window = new AssetEditWindow(_api, _org, _suppliers, _categories, null) { Owner = this };
        if (window.ShowDialog() == true)
        {
            await LoadAssetsAsync();
            if (window.CreatedCode is { } code && Confirm(this, $"Đã tạo thiết bị {code}. In tem mã vạch ngay?"))
                LabelPrinter.Print(this, new[] { new LabelItem(code, window.CreatedName) }, CompanyLine);
        }
    }

    private const string CompanyLine = "TÀI SẢN CÔNG TY - KHÔNG BÓC TEM";

    private async void EditAsset_Click(object sender, RoutedEventArgs e) => await EditSelectedAsync();

    private async void AssetGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (Can("assets")) await EditSelectedAsync();
    }

    private async Task EditSelectedAsync()
    {
        if (AssetGrid.SelectedItem is not AssetRow row)
        {
            ShowError("Chọn một thiết bị.");
            return;
        }
        try
        {
            var detail = await _api.GetAsync($"/api/assets/{row.Id}");
            var window = new AssetEditWindow(_api, _org, _suppliers, _categories, detail) { Owner = this };
            if (window.ShowDialog() == true)
                await LoadAssetsAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async void PlaceAsset_Click(object sender, RoutedEventArgs e)
    {
        var rows = AssetGrid.SelectedItems.OfType<AssetRow>().ToList();
        if (rows.Count == 0)
        {
            ShowError("Chọn thiết bị cần gán tầng/phòng (giữ Ctrl để chọn nhiều).");
            return;
        }
        if (rows.Select(r => r.BranchId).Distinct().Count() > 1)
        {
            ShowError("Các thiết bị đang chọn ở nhiều chi nhánh. Chỉ gán được trong cùng một chi nhánh.");
            return;
        }
        var choice = LocationPicker.Pick(this, _org, rows[0].BranchId);
        if (choice is null) return;
        try
        {
            foreach (var r in rows)
                await _api.PostAsync($"/api/assets/{r.Id}/location", new { departmentId = choice.Value });
            await LoadAssetsAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
            await LoadAssetsAsync();
        }
    }

    private void PrintLabels_Click(object sender, RoutedEventArgs e)
    {
        var rows = AssetGrid.SelectedItems.OfType<AssetRow>().ToList();
        if (rows.Count == 0)
        {
            ShowError("Chọn thiết bị cần in tem (giữ Ctrl hoặc Shift để chọn nhiều, Ctrl+A chọn tất cả).");
            return;
        }
        try
        {
            LabelPrinter.Print(this, rows.Select(r => new LabelItem(r.Code, r.Name)).ToList(), CompanyLine);
        }
        catch (Exception ex)
        {
            ShowError("Không in được tem: " + ex.Message);
        }
    }

    private void ScanBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyAssetFilter();

    // Súng mã vạch USB gõ mã rồi Enter: tìm đúng mã/serial, chọn dòng và cuộn tới.
    private async void ScanBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        var code = ScanBox.Text.Trim();
        if (code.Length == 0) return;
        try
        {
            var found = await _api.GetAsync($"/api/assets/by-code/{Uri.EscapeDataString(code)}");
            ScanBox.Text = string.Empty;
            var id = found.GetGuid("id");
            var row = _allAssets.FirstOrDefault(r => r.Id == id);
            if (row is not null)
            {
                AssetGrid.SelectedItem = row;
                AssetGrid.ScrollIntoView(row);
            }
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            ScanBox.SelectAll();
        }
    }

    // Quét mã ở tab Điều chuyển: phiếu nháp thì thêm thiết bị; phiếu đang nhận thì xác nhận đã nhận.
    private async void TransferScanBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        var code = TransferScanBox.Text.Trim();
        TransferScanBox.Text = string.Empty;
        if (code.Length == 0) return;
        if (TransferGrid.SelectedItem is not TransferRow transfer)
        {
            ShowError("Chọn phiếu điều chuyển trước khi quét.");
            return;
        }
        try
        {
            var asset = await _api.GetAsync($"/api/assets/by-code/{Uri.EscapeDataString(code)}");
            var detail = await _api.GetAsync($"/api/transfers/{transfer.Id}");
            var status = detail.Str("status");
            if (status == "Draft")
                await _api.PostAsync($"/api/transfers/{transfer.Id}/assets", new { assetId = asset.GetGuid("id") });
            else if (status == "AwaitingReceipt")
                await _api.PostAsync($"/api/transfers/{transfer.Id}/receive", new { assetId = asset.GetGuid("id") });
            else
                throw new ApiException($"Phiếu đang ở trạng thái {Labels.TransferStatus(status)}: chỉ quét được khi lập phiếu (nháp) hoặc khi nhận.");
            await LoadLinesAsync(transfer.Id);
            await LoadAssetsAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async void NewTransfer_Click(object sender, RoutedEventArgs e)
    {
        var window = new CreateTransferWindow(_api) { Owner = this };
        if (window.ShowDialog() == true)
            await LoadTransfersAsync();
    }

    private async void TransferGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TransferGrid.SelectedItem is TransferRow row)
        {
            try
            {
                await LoadLinesAsync(row.Id);
            }
            catch (ApiException ex)
            {
                ShowError(ex.Message);
            }
        }
    }

    private async void AddToTransfer_Click(object sender, RoutedEventArgs e)
    {
        if (AssetGrid.SelectedItem is not AssetRow asset)
        {
            ShowError("Chọn tài sản ở tab Tài sản trước.");
            return;
        }
        if (TransferGrid.SelectedItem is not TransferRow transfer)
        {
            ShowError("Chọn phiếu điều chuyển ở tab Điều chuyển trước.");
            return;
        }

        try
        {
            await _api.PostAsync($"/api/transfers/{transfer.Id}/assets", new { assetId = asset.Id });
            await LoadAssetsAsync();
            await LoadTransfersAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async void TransferAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string action })
            return;
        if (TransferGrid.SelectedItem is not TransferRow transfer)
        {
            ShowError("Chọn một phiếu điều chuyển.");
            return;
        }
        if (action == "cancel" && !Confirm(this, $"Hủy phiếu {transfer.Number}?"))
            return;

        try
        {
            // Xuất kho và hoàn tất cần ngày thực tế; hiện dùng ngày hôm nay của máy trạm.
            object? body = action is "dispatch" or "complete"
                ? new { date = DateOnly.FromDateTime(DateTime.Today) }
                : null;
            await _api.PostAsync($"/api/transfers/{transfer.Id}/{action}", body);
            await LoadAssetsAsync();
            await LoadTransfersAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async void ReceiveLine_Click(object sender, RoutedEventArgs e)
    {
        if (TransferGrid.SelectedItem is not TransferRow transfer || LineGrid.SelectedItem is not LineRow line)
        {
            ShowError("Chọn phiếu và tài sản cần nhận.");
            return;
        }

        try
        {
            await _api.PostAsync($"/api/transfers/{transfer.Id}/receive", new { assetId = line.AssetId });
            await LoadLinesAsync(transfer.Id);
            await LoadAssetsAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async void DiscrepancyLine_Click(object sender, RoutedEventArgs e)
    {
        if (TransferGrid.SelectedItem is not TransferRow transfer || LineGrid.SelectedItem is not LineRow line)
        {
            ShowError("Chọn phiếu và tài sản có chênh lệch.");
            return;
        }

        var note = PromptWindow.Ask(this, "Báo chênh lệch", $"Ghi chú cho {line.Code} (thiếu, hỏng, sai vị trí):");
        if (note is null)
            return;

        try
        {
            await _api.PostAsync($"/api/transfers/{transfer.Id}/discrepancy", new { assetId = line.AssetId, note });
            await LoadLinesAsync(transfer.Id);
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async void MarkRead_Click(object sender, RoutedEventArgs e)
    {
        if (NoteGrid.SelectedItem is not NoteRow note)
        {
            ShowError("Chọn một thông báo.");
            return;
        }

        try
        {
            await _api.PostAsync($"/api/notifications/{note.Id}/read");
            await LoadNotesAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }
}
