using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class MainWindow : Window
{
    private readonly ApiClient _api;
    private readonly bool _isAccountant;
    private Dictionary<Guid, string> _branchCodes = new();

    public MainWindow(ApiClient api, JsonElement user)
    {
        InitializeComponent();
        _api = api;

        var role = user.Str("role");
        _isAccountant = role == "Accountant";
        UserText.Text = $"{user.Str("fullName")} · {Labels.Role(role)}";

        // Chỉ kế toán được ghi; các vai trò khác chỉ xem. API vẫn kiểm tra lại độc lập.
        NewAssetButton.IsEnabled = _isAccountant;
        AddToTransferButton.IsEnabled = _isAccountant;
        NewTransferButton.IsEnabled = _isAccountant;
        foreach (var button in TransferActions.Children.OfType<Button>())
            button.IsEnabled = _isAccountant;
        foreach (var button in LineActions.Children.OfType<Button>())
            button.IsEnabled = _isAccountant;

        Loaded += async (_, _) => await ReloadAllAsync();
    }

    /// <summary>True khi người dùng bấm Đăng xuất; khi đó vòng lặp đăng nhập quay lại màn hình đăng nhập.</summary>
    public bool LoggedOut { get; private set; }

    private async Task ReloadAllAsync()
    {
        try
        {
            var branches = await _api.GetAsync("/api/branches");
            _branchCodes = branches.EnumerateArray().ToDictionary(b => b.GetGuid("id"), b => b.Str("code"));
            await LoadAssetsAsync();
            await LoadTransfersAsync();
            await LoadNotesAsync();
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
        AssetGrid.ItemsSource = items.EnumerateArray().Select(a => new AssetRow(
            a.GetGuid("id"),
            a.Str("code"),
            a.Str("name"),
            BranchCode(a.GuidOrNull("currentBranchId")),
            Labels.AssetStatus(a.Str("status")),
            a.TryGetProperty("cost", out var cost) ? cost.GetDecimal().ToString("N0", CultureInfo.InvariantCulture) : string.Empty))
            .ToList();
    }

    private async Task LoadTransfersAsync()
    {
        var selected = (TransferGrid.SelectedItem as TransferRow)?.Id;
        var items = await _api.GetAsync("/api/transfers");
        var rows = items.EnumerateArray().Select(t => new TransferRow(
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
        var window = new CreateAssetWindow(_api) { Owner = this };
        if (window.ShowDialog() == true)
            await LoadAssetsAsync();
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
