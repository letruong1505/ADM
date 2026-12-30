using System.Diagnostics;
using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>Các tab thêm cho chuỗi Bar, KTV: Đơn vị, Nhà cung cấp, Cảnh báo, Tài khoản, Thông tin bản quyền, Cài đặt.</summary>
public partial class MainWindow
{
    private sealed record NodeTag(string Kind, Guid Id, Guid BranchId);

    private readonly TreeView _orgTree = new();
    private readonly DataGrid _orgAssets = ReadOnlyGrid();
    private readonly TextBlock _orgInfo = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBox _orgScan = new() { Width = 200 };
    private readonly DataGrid _supplierGrid = ReadOnlyGrid();
    private readonly DataGrid _alertGrid = ReadOnlyGrid();
    private readonly TabItem _alertTab = new() { Header = "Cảnh báo", Tag = "\uE7BA" };
    private readonly DataGrid _userGrid = ReadOnlyGrid();
    private readonly StackPanel _licensePanel = new() { Margin = new Thickness(12) };
    private readonly StackPanel _settingsPanel = new() { Margin = new Thickness(12) };
    private JsonElement _license;

    private static DataGrid ReadOnlyGrid() => new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, CanUserAddRows = false
    };

    private static DataGridTextColumn Col(string header, string path, double width = 120) =>
        new() { Header = header, Binding = new System.Windows.Data.Binding(path), Width = new DataGridLength(width) };

    /// <summary>Cột trạng thái tô màu theo giá trị (kiểu StatusText trong App.xaml).</summary>
    private static DataGridTextColumn StatusCol(string header, string path, double width = 120)
    {
        var c = Col(header, path, width);
        c.ElementStyle = (Style)Application.Current.FindResource("StatusText");
        return c;
    }

    private static DataGridTextColumn StarCol(string header, string path) =>
        new() { Header = header, Binding = new System.Windows.Data.Binding(path), Width = new DataGridLength(1, DataGridLengthUnitType.Star) };

    private void BuildExtraTabs()
    {
        Tabs.Items.Insert(0, BuildOrgTab());
        // Điều chuyển nội bộ đứng ngay sau Điều chuyển.
        var transferTab = Tabs.Items.OfType<TabItem>().First(t => (t.Header as string) == "Điều chuyển");
        Tabs.Items.Insert(Tabs.Items.IndexOf(transferTab) + 1, BuildInternalTab());
        Tabs.Items.Add(BuildSupplierTab());
        Tabs.Items.Add(BuildAlertTab());
        if (_isAdmin) Tabs.Items.Add(BuildUserTab());
        Tabs.Items.Add(new TabItem { Header = "Cài đặt", Tag = "\uE713", Content = new ScrollViewer { Content = _settingsPanel } });
        Tabs.Items.Add(new TabItem { Header = "Thông tin bản quyền", Tag = "\uEB95", Content = new ScrollViewer { Content = _licensePanel } });
        Tabs.Items.Add(BuildGuideTab());
        // Vận hành đứng ngay dưới Tài sản.
        var assetTab = Tabs.Items.OfType<TabItem>().First(t => (t.Header as string) == "Tài sản");
        Tabs.Items.Insert(Tabs.Items.IndexOf(assetTab) + 1, BuildOperationsTab());
    }

    private async Task ReloadExtraTabsAsync()
    {
        RenderOrgTree();
        _supplierGrid.ItemsSource = (await _api.GetAsync("/api/suppliers")).EnumerateArray().Select(s => new SupplierRow(
            s.GetGuid("id"), s.Str("name"), s.Str("taxCode"), s.Str("contactName"), s.Str("phone"), s.Str("zalo"),
            s.Str("email"), s.Str("address"), s.Str("note"), s.TryGetProperty("isActive", out var a) && a.GetBoolean())).ToList();
        await LoadAlertsAsync();
        await LoadOperationsAsync();
        if (_isAdmin) await LoadUsersAsync();
        await LoadLicenseAsync();
    }

    // ===================== Đơn vị =====================

    private TabItem BuildOrgTab()
    {
        var addBranch = UiKit.Button("+ Thêm chi nhánh");
        addBranch.Style = (Style)FindResource("AccentButton");
        var editBranch = UiKit.Button("Sửa chi nhánh");
        var addFloor = UiKit.Button("Thêm tầng/khu");
        var addRoom = UiKit.Button("Thêm phòng/quầy/kho");
        var rename = UiKit.Button("Đổi tên vị trí");
        var remove = UiKit.Button("Xóa vị trí");
        foreach (var b in new[] { addBranch, editBranch, addFloor, addRoom, rename, remove }) b.Margin = new Thickness(0, 0, 8, 0);
        addBranch.IsEnabled = editBranch.IsEnabled = _isAdmin;
        addFloor.IsEnabled = addRoom.IsEnabled = rename.IsEnabled = remove.IsEnabled = Can("assets");

        addBranch.Click += async (_, _) => await EditBranchAsync(null);
        editBranch.Click += async (_, _) =>
        {
            if (SelectedNode() is { Kind: "branch" } n) await EditBranchAsync(_org.Branches.First(b => b.Id == n.Id));
            else ShowError("Chọn một chi nhánh trong cây.");
        };
        addFloor.Click += async (_, _) =>
        {
            if (SelectedNode() is not { } n || n.Kind is "province" or "none") { ShowError("Chọn chi nhánh cần thêm tầng/khu."); return; }
            await AddLocationAsync(n.BranchId, null, "Floor");
        };
        addRoom.Click += async (_, _) =>
        {
            if (SelectedNode() is not { } n || n.Kind is "province" or "none") { ShowError("Chọn chi nhánh hoặc tầng/khu cần thêm phòng."); return; }
            Guid? parent = null;
            if (n.Kind == "location")
            {
                var loc = _org.Locations.First(l => l.Id == n.Id);
                parent = loc.ParentId ?? loc.Id;
            }
            await AddLocationAsync(n.BranchId, parent, "Room");
        };
        rename.Click += async (_, _) =>
        {
            if (SelectedNode() is not { Kind: "location" } n) { ShowError("Chọn tầng/phòng cần đổi tên."); return; }
            var name = PromptWindow.Ask(this, "Đổi tên", "Tên mới:");
            if (name is null) return;
            await Run(async () => await _api.PutAsync($"/api/locations/{n.Id}", new { name }));
        };
        remove.Click += async (_, _) =>
        {
            if (SelectedNode() is not { Kind: "location" } n) { ShowError("Chọn tầng/phòng cần xóa."); return; }
            if (!Confirm(this, "Xóa vị trí này? Chỉ xóa được khi không còn phòng hay thiết bị bên trong.")) return;
            await Run(async () => await _api.DeleteAsync($"/api/locations/{n.Id}"));
        };

        _orgTree.SelectedItemChanged += (_, _) => ShowOrgAssets();
        _orgAssets.Columns.Add(Col("Mã", "Code", 110));
        _orgAssets.Columns.Add(StarCol("Tên", "Name"));
        _orgAssets.Columns.Add(Col("Tầng/phòng", "Location", 150));
        _orgAssets.Columns.Add(Col("SL", "Quantity", 40));
        _orgAssets.Columns.Add(StatusCol("Trạng thái", "Status", 110));
        _orgScan.ToolTip = "Chọn tầng/phòng trong cây, đặt con trỏ vào đây rồi bắn súng mã vạch để gán thiết bị vào vị trí đó";
        _orgScan.KeyDown += async (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            var code = _orgScan.Text.Trim();
            _orgScan.Text = string.Empty;
            if (code.Length == 0) return;
            if (SelectedNode() is not { Kind: "location" } n) { ShowError("Chọn tầng/phòng trong cây trước khi quét."); return; }
            await Run(async () =>
            {
                var asset = await _api.GetAsync($"/api/assets/by-code/{Uri.EscapeDataString(code)}");
                await _api.PostAsync($"/api/assets/{asset.GetGuid("id")}/location", new { departmentId = n.Id });
            });
        };

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var b in new[] { addBranch, editBranch, addFloor, addRoom, rename, remove }) toolbar.Children.Add(b);

        var right = new DockPanel { Margin = new Thickness(12, 0, 0, 0) };
        var scanRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        scanRow.Children.Add(new TextBlock { Text = "Quét mã để gán vào vị trí đang chọn:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        scanRow.Children.Add(_orgScan);
        _orgScan.IsEnabled = Can("assets");
        DockPanel.SetDock(_orgInfo, Dock.Top);
        DockPanel.SetDock(scanRow, Dock.Top);
        right.Children.Add(_orgInfo);
        right.Children.Add(scanRow);
        right.Children.Add(_orgAssets);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(_orgTree);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        var root = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(grid);
        return new TabItem { Header = "Đơn vị", Tag = "\uE80F", Content = root };
    }

    private NodeTag? SelectedNode() => (_orgTree.SelectedItem as TreeViewItem)?.Tag as NodeTag;

    private void RenderOrgTree()
    {
        var keep = SelectedNode();
        _orgTree.Items.Clear();
        TreeViewItem? reselect = null;

        TreeViewItem BranchNode(BranchInfo b)
        {
            var count = _allAssets.Count(a => a.BranchId == b.Id);
            var node = new TreeViewItem { Header = $"{b.Code} - {b.Name} ({count})", Tag = new NodeTag("branch", b.Id, b.Id), IsExpanded = true };
            if (keep?.Id == b.Id) reselect = node;
            var locs = _org.LocationsOf(b.Id).ToList();
            foreach (var top in locs.Where(l => l.ParentId is null).OrderBy(l => l.Name))
            {
                var topNode = new TreeViewItem { Header = $"{top.Name} · {Labels.LocationKind(top.Kind)}", Tag = new NodeTag("location", top.Id, b.Id), IsExpanded = true };
                if (keep?.Id == top.Id) reselect = topNode;
                foreach (var child in locs.Where(l => l.ParentId == top.Id).OrderBy(l => l.Name))
                {
                    var n = _allAssets.Count(a => a.LocationId == child.Id);
                    var childNode = new TreeViewItem { Header = $"{child.Name} · {Labels.LocationKind(child.Kind)} ({n})", Tag = new NodeTag("location", child.Id, b.Id) };
                    if (keep?.Id == child.Id) reselect = childNode;
                    topNode.Items.Add(childNode);
                }
                node.Items.Add(topNode);
            }
            return node;
        }

        foreach (var p in _org.Provinces)
        {
            var pNode = new TreeViewItem { Header = $"Tỉnh {p.Name}", Tag = new NodeTag("province", p.Id, Guid.Empty), IsExpanded = true, FontWeight = FontWeights.SemiBold };
            if (keep?.Id == p.Id) reselect = pNode;
            foreach (var b in _org.Branches.Where(b => b.ProvinceId == p.Id))
            {
                var bn = BranchNode(b);
                bn.FontWeight = FontWeights.Normal;
                pNode.Items.Add(bn);
            }
            _orgTree.Items.Add(pNode);
        }
        var orphan = _org.Branches.Where(b => b.ProvinceId is null || _org.Provinces.All(p => p.Id != b.ProvinceId)).ToList();
        if (orphan.Count > 0)
        {
            var oNode = new TreeViewItem { Header = "(Chưa xếp tỉnh)", Tag = new NodeTag("none", Guid.Empty, Guid.Empty), IsExpanded = true };
            foreach (var b in orphan) oNode.Items.Add(BranchNode(b));
            _orgTree.Items.Add(oNode);
        }
        if (_orgTree.Items.Count == 0)
            _orgInfo.Text = _isAdmin
                ? "Chưa có chi nhánh. Bấm Thêm chi nhánh: chọn tỉnh có sẵn hoặc bấm + để tạo tỉnh mới, rồi thêm tầng, phòng và gán thiết bị."
                : "Chưa có chi nhánh nào trong phạm vi được giao.";
        if (reselect is not null) reselect.IsSelected = true;
        ShowOrgAssets();
    }

    private void ShowOrgAssets()
    {
        var n = SelectedNode();
        if (n is null)
        {
            _orgAssets.ItemsSource = null;
            return;
        }
        IEnumerable<AssetRow> rows = n.Kind switch
        {
            "province" => _allAssets.Where(a => _org.Branches.Any(b => b.Id == a.BranchId && b.ProvinceId == n.Id)),
            "branch" => _allAssets.Where(a => a.BranchId == n.Id),
            "location" => _allAssets.Where(a => a.LocationId == n.Id || _org.Locations.Any(l => l.Id == a.LocationId && l.ParentId == n.Id)),
            _ => Enumerable.Empty<AssetRow>()
        };
        var list = rows.ToList();
        _orgAssets.ItemsSource = list;
        if (n.Kind == "branch" && _org.Branches.FirstOrDefault(b => b.Id == n.Id) is { } br)
            _orgInfo.Text = $"Chi nhánh {br.Code} - {br.Name}. Địa chỉ: {br.Address}. Quản lý: {br.ManagerName}. {list.Count} thiết bị.";
        else
            _orgInfo.Text = $"{list.Count} thiết bị.";
    }

    private async Task EditBranchAsync(BranchInfo? existing)
    {
        var window = new BranchWindow(_api, _org, existing) { Owner = this };
        if (window.ShowDialog() == true)
            await ReloadAllAsync();
        else if (window.ProvincesChanged)
            await ReloadAllAsync();
    }

    private async Task AddLocationAsync(Guid branchId, Guid? parentId, string defaultKind)
    {
        var dlg = UiKit.Dialog(this, defaultKind == "Floor" ? "Thêm tầng/khu" : "Thêm phòng, quầy, kho", 420);
        var name = new TextBox();
        var kind = new ComboBox
        {
            ItemsSource = defaultKind == "Floor"
                ? new[] { new Item<string>("Floor", "Tầng/khu") }
                : new[] { new Item<string>("Room", "Phòng hát"), new Item<string>("Bar", "Quầy bar"), new Item<string>("Storage", "Kho"),
                          new Item<string>("Office", "Văn phòng"), new Item<string>("Other", "Khác") },
            SelectedIndex = 0
        };
        var parentText = parentId is { } p ? _org.Locations.FirstOrDefault(l => l.Id == p)?.Name ?? string.Empty : "(trực tiếp trong chi nhánh)";
        var ok = UiKit.Button("Thêm", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        var error = UiKit.Error();
        ok.Click += async (_, _) =>
        {
            try
            {
                await _api.PostAsync($"/api/branches/{branchId}/locations", new
                {
                    name = name.Text.Trim(), kind = (kind.SelectedItem as Item<string>)!.Value, parentId
                });
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { UiKit.Form(("Thuộc", new TextBlock { Text = parentText }), ("Tên", name), ("Loại", kind)), error, UiKit.Buttons(ok, cancel) }
        };
        if (dlg.ShowDialog() == true)
            await ReloadAllAsync();
    }

    private async Task Run(Func<Task> action)
    {
        try
        {
            await action();
            await ReloadAllAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    // ===================== Nhà cung cấp =====================

    private TabItem BuildSupplierTab()
    {
        _supplierGrid.Columns.Add(Col("Tên", "Name", 220));
        _supplierGrid.Columns.Add(Col("MST", "TaxCode", 100));
        _supplierGrid.Columns.Add(Col("Người liên hệ", "ContactName", 140));
        _supplierGrid.Columns.Add(Col("Điện thoại", "Phone", 110));
        _supplierGrid.Columns.Add(Col("Zalo", "Zalo", 110));
        _supplierGrid.Columns.Add(Col("Email", "Email", 160));
        _supplierGrid.Columns.Add(StarCol("Địa chỉ", "Address"));
        _supplierGrid.Columns.Add(StatusCol("Trạng thái", "ActiveText", 130));
        var add = UiKit.Button("Thêm nhà cung cấp");
        var edit = UiKit.Button("Sửa");
        add.Margin = edit.Margin = new Thickness(0, 0, 8, 0);
        add.IsEnabled = edit.IsEnabled = Can("suppliers");
        add.Click += async (_, _) => { if (SupplierWindow.Edit(this, _api, null)) await ReloadAllAsync(); };
        edit.Click += async (_, _) =>
        {
            if (_supplierGrid.SelectedItem is not SupplierRow row) { ShowError("Chọn một nhà cung cấp."); return; }
            if (SupplierWindow.Edit(this, _api, row)) await ReloadAllAsync();
        };
        _supplierGrid.MouseDoubleClick += async (_, _) =>
        {
            if (Can("suppliers") && _supplierGrid.SelectedItem is SupplierRow row && SupplierWindow.Edit(this, _api, row)) await ReloadAllAsync();
        };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { add, edit } };
        var root = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(_supplierGrid);
        return new TabItem { Header = "Nhà cung cấp", Tag = "\uE719", Content = root };
    }

    // ===================== Cảnh báo =====================

    private TabItem BuildAlertTab()
    {
        _alertGrid.Columns.Add(StatusCol("Loại", "Kind", 175));
        _alertGrid.Columns.Add(Col("Mã", "Code", 120));
        _alertGrid.Columns.Add(Col("Tên", "Name", 200));
        _alertGrid.Columns.Add(Col("Chi nhánh", "Branch", 90));
        _alertGrid.Columns.Add(Col("Ngày", "Date", 90));
        _alertGrid.Columns.Add(StarCol("Nội dung", "Message"));
        _alertGrid.MouseDoubleClick += (_, _) =>
        {
            if (_alertGrid.SelectedItem is AlertRow { AssetId: { } id } && _allAssets.FirstOrDefault(a => a.Id == id) is { } row)
            {
                ScanBox.Text = string.Empty;
                Tabs.SelectedItem = Tabs.Items.OfType<TabItem>().First(t => (t.Header as string) == "Tài sản");
                AssetGrid.SelectedItem = row;
                AssetGrid.ScrollIntoView(row);
            }
        };
        var root = new DockPanel { Margin = new Thickness(8) };
        var hint = UiKit.Hint("Thiết bị đã hết hoặc sắp hết khấu hao/phân bổ, sắp hết bảo hành, và phiếu điều chuyển quá hạn chưa nhận. Bấm đúp một dòng để mở thiết bị. Ngưỡng cảnh báo chỉnh ở mục Cài đặt.");
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(hint);
        root.Children.Add(_alertGrid);
        _alertTab.Content = root;
        return _alertTab;
    }

    private async Task LoadAlertsAsync()
    {
        var items = await _api.GetAsync("/api/alerts");
        var rows = items.EnumerateArray().Select(a => new AlertRow(
            Labels.AlertKind(a.Str("kind")), a.Str("code"), a.Str("name"), BranchCode(a.GuidOrNull("branchId")),
            Labels.Date(a.DateOrNull("date")), a.Str("message"), a.GuidOrNull("assetId"))).ToList();
        _alertGrid.ItemsSource = rows;
        _alertTab.Header = rows.Count == 0 ? "Cảnh báo" : $"Cảnh báo ({rows.Count})";
    }

    private async Task ShowAlertsOnStartAsync()
    {
        if (_alertGrid.ItemsSource is not List<AlertRow> rows || rows.Count == 0) return;
        await Task.Yield();
        var ended = rows.Count(r => r.Kind == Labels.AlertKind("DepreciationEnded"));
        var ending = rows.Count(r => r.Kind == Labels.AlertKind("DepreciationEnding"));
        var warranty = rows.Count(r => r.Kind == Labels.AlertKind("WarrantyEnding"));
        var transfer = rows.Count(r => r.Kind == Labels.AlertKind("TransferOverdue"));
        var text = $"Có {rows.Count} cảnh báo:\n- Đã hết khấu hao/phân bổ: {ended}\n- Sắp hết khấu hao/phân bổ: {ending}\n- Sắp hết bảo hành: {warranty}\n- Phiếu chuyển quá hạn: {transfer}\n\nMở tab Cảnh báo để xem?";
        if (MessageBox.Show(this, text, "Cảnh báo", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            Tabs.SelectedItem = _alertTab;
    }

    // ===================== Tài khoản =====================

    private TabItem BuildUserTab()
    {
        _userGrid.Columns.Add(Col("Tên đăng nhập", "Username", 130));
        _userGrid.Columns.Add(Col("Họ tên", "FullName", 180));
        _userGrid.Columns.Add(Col("Vai trò", "Role", 140));
        _userGrid.Columns.Add(StarCol("Phạm vi", "Scope"));
        _userGrid.Columns.Add(Col("Quyền thao tác", "Permissions", 230));
        _userGrid.Columns.Add(Col("Email", "Email", 170));
        _userGrid.Columns.Add(StatusCol("Trạng thái", "Status", 150));
        var add = UiKit.Button("Thêm tài khoản");
        var access = UiKit.Button("Phân quyền");
        var reset = UiKit.Button("Đặt lại mật khẩu");
        var lockBtn = UiKit.Button("Khóa");
        var unlock = UiKit.Button("Mở khóa");
        foreach (var b in new[] { add, access, reset, lockBtn, unlock }) b.Margin = new Thickness(0, 0, 8, 0);
        add.Click += async (_, _) => { if (UserWindow.Show(this, _api, _org, null)) await LoadUsersAsync(); };
        access.Click += async (_, _) =>
        {
            if (_userGrid.SelectedItem is not UserRow u) { ShowError("Chọn một tài khoản."); return; }
            if (UserWindow.Show(this, _api, _org, u.Raw)) await LoadUsersAsync();
        };
        reset.Click += async (_, _) =>
        {
            if (_userGrid.SelectedItem is not UserRow u) { ShowError("Chọn một tài khoản."); return; }
            var pwd = PromptWindow.Ask(this, "Đặt lại mật khẩu", $"Mật khẩu tạm cho {u.Username} (ít nhất 8 ký tự, có chữ hoa, chữ thường, số, ký tự đặc biệt). Người dùng phải đổi ở lần đăng nhập tới:");
            if (pwd is null) return;
            await RunUsers(async () => await _api.PostAsync($"/api/admin/users/{u.Id}/reset-password", new { temporaryPassword = pwd }));
        };
        lockBtn.Click += async (_, _) =>
        {
            if (_userGrid.SelectedItem is not UserRow u) { ShowError("Chọn một tài khoản."); return; }
            if (!Confirm(this, $"Khóa tài khoản {u.Username}? Người này bị đăng xuất ngay.")) return;
            await RunUsers(async () => await _api.PostAsync($"/api/admin/users/{u.Id}/deactivate"));
        };
        unlock.Click += async (_, _) =>
        {
            if (_userGrid.SelectedItem is not UserRow u) { ShowError("Chọn một tài khoản."); return; }
            await RunUsers(async () => await _api.PostAsync($"/api/admin/users/{u.Id}/activate"));
        };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { add, access, reset, lockBtn, unlock } };
        var root = new DockPanel { Margin = new Thickness(8) };
        var hint = UiKit.Hint("Kế toán trưởng (phạm vi toàn bộ) cấp tài khoản cho kế toán khác theo tỉnh hoặc theo chi nhánh. Kế toán theo tỉnh thấy cả chi nhánh mở sau trong tỉnh đó. Thêm email cho từng tài khoản (chọn tài khoản, bấm Phân quyền) để người dùng tự lấy lại mật khẩu bằng mã OTP qua email.");
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(hint);
        root.Children.Add(_userGrid);
        return new TabItem { Header = "Tài khoản", Tag = "\uE77B", Content = root };
    }

    private async Task RunUsers(Func<Task> action)
    {
        try
        {
            await action();
            await LoadUsersAsync();
        }
        catch (ApiException ex)
        {
            ShowError(ex.Message);
        }
    }

    private async Task LoadUsersAsync()
    {
        var users = await _api.GetAsync("/api/admin/users");
        _userGrid.ItemsSource = users.EnumerateArray().Select(u =>
        {
            var all = u.TryGetProperty("allBranches", out var a) && a.ValueKind == JsonValueKind.True;
            var provinces = u.TryGetProperty("provinceIds", out var pi) ? pi.EnumerateArray().Select(x => x.GetGuid()).ToList() : new List<Guid>();
            var branches = u.TryGetProperty("branchIds", out var bi) ? bi.EnumerateArray().Select(x => x.GetGuid()).ToList() : new List<Guid>();
            var scope = all
                ? "Toàn bộ"
                : string.Join(", ", provinces.Select(p => "Tỉnh " + (_org.Provinces.FirstOrDefault(x => x.Id == p)?.Name ?? "?"))
                    .Concat(branches.Select(b => _org.Branches.FirstOrDefault(x => x.Id == b)?.Code ?? "?")));
            var active = u.TryGetProperty("isActive", out var ia) && ia.ValueKind == JsonValueKind.True;
            var must = u.TryGetProperty("mustChangePassword", out var m) && m.ValueKind == JsonValueKind.True;
            var role = u.Str("role") == "Accountant" && all ? "Kế toán trưởng" : Labels.Role(u.Str("role"));
            var perms = u.TryGetProperty("permissions", out var pe) && pe.ValueKind == JsonValueKind.Array
                ? pe.EnumerateArray().Select(x => x.GetString() switch
                {
                    "assets" => "Tài sản", "transfers" => "Điều chuyển", "internal" => "Nội bộ", "suppliers" => "Nhà cung cấp",
                    "operations" => "Vận hành", var o => o
                }).ToList()
                : new List<string?>();
            return new UserRow(u.GetGuid("id"), u.Str("username"), u.Str("fullName"), u.Str("email"), role, scope,
                !active ? "Đã khóa" : must ? "Chờ đổi mật khẩu" : "Hoạt động", active, u.Clone(),
                perms.Count == 0 ? "Chỉ xem" : perms.Count == UserWindow.PermissionList.Length ? "Đủ quyền" : string.Join(", ", perms));
        }).ToList();
        // Kế toán trưởng vừa sửa email của chính mình: cập nhật để mục Email gửi mã OTP hiện đúng.
        if ((_userGrid.ItemsSource as List<UserRow>)?.FirstOrDefault(r => r.Id == _myId) is { } mine)
            _myEmail = mine.Email;
    }

    // ===================== Thông tin bản quyền, Cài đặt =====================

    private async Task LoadLicenseAsync()
    {
        _license = await _api.GetAsync("/api/license");
        var state = _license.Str("state");
        var days = _license.Str("daysLeft");
        LicenseText.Text = state switch
        {
            "trial" => $"Dùng thử: còn {days} ngày",
            "trial-over" => "Hết dùng thử: chỉ xem",
            "expired" => "Bản quyền hết hạn: chỉ xem",
            "revoked" => "Bản quyền bị thu hồi: chỉ xem",
            "active" => string.IsNullOrEmpty(_license.Str("expires")) ? "Bản quyền vĩnh viễn" : $"Bản quyền đến {_license.Str("expires")}",
            _ => string.Empty
        };
        // Huy hiệu trên thanh tiêu đề: vàng khi dùng thử, đỏ khi chỉ xem, xanh lá khi đã kích hoạt.
        var readOnly = state is "trial-over" or "expired" or "revoked";
        LicenseBadge.Visibility = LicenseText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        LicenseBadge.Background = new System.Windows.Media.SolidColorBrush(readOnly
            ? System.Windows.Media.Color.FromRgb(0xFD, 0xE2, 0xE2)
            : state == "active" ? System.Windows.Media.Color.FromRgb(0xDC, 0xF5, 0xE3) : System.Windows.Media.Color.FromRgb(0xFF, 0xC9, 0x4A));
        LicenseText.Foreground = new System.Windows.Media.SolidColorBrush(readOnly
            ? System.Windows.Media.Color.FromRgb(0xA6, 0x1B, 0x1B)
            : state == "active" ? System.Windows.Media.Color.FromRgb(0x11, 0x80, 0x3A) : System.Windows.Media.Color.FromRgb(0x5A, 0x3B, 0x00));

        AlertSettingsView? settings = null;
        try
        {
            var s = await _api.GetAsync("/api/settings/alerts");
            settings = new AlertSettingsView(s.Str("depreciationWarnMonths"), s.Str("warrantyWarnDays"), s.Str("transferOverdueDays"), s.Str("fixedAssetThreshold"));
        }
        catch (ApiException)
        {
            // Không có cài đặt: bỏ qua phần cài đặt.
        }
        RenderLicensePanel(settings);
        if (_isAdmin) await AddEmailSectionAsync();
    }

    /// <summary>Nhắc kế toán trưởng một lần mỗi lần đăng nhập nếu chưa có email hoặc chưa cài hộp thư gửi mã OTP.</summary>
    private async Task RemindEmailSetupAsync()
    {
        if (!_isAdmin) return;
        try
        {
            var s = await _api.GetAsync("/api/admin/settings/email");
            var configured = s.Str("host").Length > 0 && s.Str("fromAddress").Length > 0;
            if (configured && _myEmail.Length > 0) return;
            var missing = new List<string>();
            if (_myEmail.Length == 0) missing.Add("- Thêm email cho tài khoản của bạn: tab Tài khoản, chọn tài khoản, bấm Phân quyền.");
            if (!configured) missing.Add("- Cài hộp thư gửi mã: mục Cài đặt, phần Email gửi mã OTP.");
            MessageBox.Show(this, "Để bạn và các kế toán tự lấy lại mật khẩu bằng mã OTP qua email khi quên, cần:\n\n" + string.Join("\n", missing),
                "Khôi phục mật khẩu qua email", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (ApiException) { }
    }

    private async Task AddEmailSectionAsync()
    {
        JsonElement s;
        try { s = await _api.GetAsync("/api/admin/settings/email"); }
        catch (ApiException) { return; }

        var host = new TextBox { Text = s.Str("host"), Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        var port = new TextBox { Text = s.Str("port") is { Length: > 0 } p ? p : "587", Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
        var security = new ComboBox
        {
            Width = 240, HorizontalAlignment = HorizontalAlignment.Left,
            ItemsSource = new[]
            {
                new Item<string>("auto", "Tự động"), new Item<string>("starttls", "STARTTLS (thường dùng cổng 587)"),
                new Item<string>("ssl", "SSL (thường dùng cổng 465)"), new Item<string>("none", "Không mã hóa")
            }
        };
        UiKit.SelectValue(security, s.Str("security") is { Length: > 0 } sec ? sec : "auto");
        var user = new TextBox { Text = s.Str("username"), Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        var password = new PasswordBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        var from = new TextBox { Text = s.Str("fromAddress"), Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        var fromName = new TextBox { Text = s.Str("fromName") is { Length: > 0 } fn ? fn : "Quản lý tài sản", Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        var passwordNote = s.TryGetProperty("passwordUnreadable", out var pu) && pu.ValueKind == JsonValueKind.True
            ? "Mật khẩu đã lưu không đọc được (máy chủ cài lại?). Nhập lại rồi bấm Lưu."
            : s.TryGetProperty("hasPassword", out var hp) && hp.ValueKind == JsonValueKind.True ? "Đã lưu. Để trống là giữ mật khẩu cũ." : "Chưa có.";

        var gmail = UiKit.Button("Điền sẵn Gmail");
        gmail.Click += (_, _) =>
        {
            host.Text = "smtp.gmail.com";
            port.Text = "587";
            UiKit.SelectValue(security, "starttls");
            if (from.Text.Length == 0) from.Text = user.Text;
        };
        var save = UiKit.Button("Lưu cài đặt email");
        save.Style = (Style)FindResource("AccentButton");
        save.Click += async (_, _) =>
        {
            try
            {
                if (!int.TryParse(port.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var portNo))
                    throw new ApiException("Cổng SMTP là số, thường là 587.");
                await _api.PutAsync("/api/admin/settings/email", new
                {
                    host = host.Text.Trim(), port = portNo, security = (security.SelectedItem as Item<string>)?.Value ?? "auto",
                    username = user.Text.Trim(), password = password.Password.Length > 0 ? password.Password : null,
                    fromAddress = from.Text.Trim(), fromName = fromName.Text.Trim()
                });
                password.Clear();
                MessageBox.Show(this, "Đã lưu cài đặt email. Bấm \"Gửi thử\" để kiểm tra.", "Email gửi mã OTP");
            }
            catch (ApiException ex) { ShowError(ex.Message); }
        };
        var test = UiKit.Button("Gửi thử tới email của tôi");
        test.Click += async (_, _) =>
        {
            test.IsEnabled = false;
            try
            {
                var r = await _api.PostAsync("/api/admin/settings/email/test", new { to = (string?)null });
                MessageBox.Show(this, $"Đã gửi thư thử tới {r.Str("sentTo")}. Mở hộp thư để kiểm tra (xem cả thư mục Spam).", "Email gửi mã OTP");
            }
            catch (ApiException ex) { ShowError(ex.Message); }
            finally { test.IsEnabled = true; }
        };
        foreach (var b in new[] { save, test, gmail }) b.Margin = new Thickness(0, 0, 8, 0);

        _settingsPanel.Children.Add(new TextBlock { Text = "Email gửi mã OTP (khôi phục mật khẩu)", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 8) });
        _settingsPanel.Children.Add(UiKit.Hint("Khi quên mật khẩu, người dùng bấm \"Quên mật khẩu?\" ở màn đăng nhập và nhận mã OTP 6 số qua email của tài khoản. " +
            "Dùng Gmail: bật Xác minh 2 bước cho tài khoản Gmail, tạo Mật khẩu ứng dụng (16 ký tự) rồi dán vào ô mật khẩu. Mật khẩu được mã hóa trên máy chủ và không hiện lại."));
        _settingsPanel.Children.Add(UiKit.Form(
            ("Máy chủ SMTP", host),
            ("Cổng", port),
            ("Bảo mật", security),
            ("Tài khoản đăng nhập", user),
            ("Mật khẩu ứng dụng", new StackPanel { Children = { password, new TextBlock { Text = passwordNote, Foreground = System.Windows.Media.Brushes.Gray } } }),
            ("Email gửi đi", from),
            ("Tên người gửi", fromName),
            ("Email của bạn", new TextBlock { Text = _myEmail.Length > 0 ? _myEmail : "Chưa có: tab Tài khoản, chọn tài khoản của bạn, bấm Phân quyền để thêm.", TextWrapping = TextWrapping.Wrap })));
        _settingsPanel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { save, test, gmail } });
    }

    private sealed record AlertSettingsView(string DepMonths, string WarrantyDays, string TransferDays, string Threshold);

    private void RenderLicensePanel(AlertSettingsView? settings)
    {
        _licensePanel.Children.Clear();
        _settingsPanel.Children.Clear();
        var stateText = _license.Str("state") switch
        {
            "trial" => $"Đang dùng thử, còn {_license.Str("daysLeft")} ngày (đến {_license.Str("trialEnd")}).",
            "trial-over" => "Đã hết thời gian dùng thử. Phần mềm chỉ cho xem.",
            "expired" => "Bản quyền đã hết hạn. Phần mềm chỉ cho xem.",
            "revoked" => "Bản quyền đã bị thu hồi. Phần mềm chỉ cho xem.",
            "active" => "Đã kích hoạt.",
            var s => s
        };
        var machine = new TextBox { Text = _license.Str("machine"), IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 15, Width = 230 };
        var copy = UiKit.Button("Chép mã máy");
        copy.Margin = new Thickness(8, 0, 0, 0);
        copy.Click += (_, _) => Clipboard.SetText(machine.Text);
        var machineRow = new StackPanel { Orientation = Orientation.Horizontal, Children = { machine, copy } };

        _licensePanel.Children.Add(new TextBlock { Text = "Bản quyền", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        _licensePanel.Children.Add(UiKit.Form(
            ("Mã máy chủ", machineRow),
            ("Trạng thái", new TextBlock { Text = stateText, TextWrapping = TextWrapping.Wrap }),
            ("Khách hàng", new TextBlock { Text = _license.Str("customer") }),
            ("Số bản quyền", new TextBlock { Text = _license.Str("licenseId") }),
            ("Hạn dùng", new TextBlock { Text = string.IsNullOrEmpty(_license.Str("licenseId")) ? string.Empty : (string.IsNullOrEmpty(_license.Str("expires")) ? "Vĩnh viễn" : _license.Str("expires")) }),
            ("Số chi nhánh tối đa", new TextBlock { Text = string.IsNullOrEmpty(_license.Str("branchLimit")) || _license.Str("branchLimit") == "0" ? "Không giới hạn" : _license.Str("branchLimit") }),
            ("Ghi chú", new TextBlock { Text = _license.Str("note"), TextWrapping = TextWrapping.Wrap })));

        var claim = UiKit.Button("Kiểm tra bản quyền online");
        var enter = UiKit.Button("Nhập mã kích hoạt");
        var buy = UiKit.Button("Mở trang mua bản quyền");
        foreach (var b in new[] { claim, enter, buy }) b.Margin = new Thickness(0, 0, 8, 0);
        claim.IsEnabled = enter.IsEnabled = _isAdmin;
        claim.Click += async (_, _) =>
        {
            try
            {
                var r = await _api.PostAsync("/api/license/claim");
                MessageBox.Show(this, r.TryGetProperty("received", out var got) && got.GetBoolean()
                    ? "Đã nhận mã kích hoạt từ máy chủ bản quyền."
                    : "Máy chủ bản quyền chưa có mã mới cho máy này. Nếu anh/chị vừa thanh toán, đợi vài phút rồi thử lại.", "Bản quyền");
                await LoadLicenseAsync();
            }
            catch (ApiException ex) { ShowError(ex.Message); }
        };
        enter.Click += async (_, _) =>
        {
            var key = PromptWindow.Ask(this, "Nhập mã kích hoạt", "Dán đầy đủ mã kích hoạt (bắt đầu bằng DS1.):");
            if (key is null) return;
            try
            {
                await _api.PostAsync("/api/license/activate", new { key });
                await LoadLicenseAsync();
                MessageBox.Show(this, "Kích hoạt thành công.", "Bản quyền");
            }
            catch (ApiException ex) { ShowError(ex.Message); }
        };
        buy.Click += (_, _) =>
        {
            var url = _license.Str("buyUrl");
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        };
        _licensePanel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { claim, enter, buy } });
        _licensePanel.Children.Add(UiKit.Hint("Máy chủ tự hỏi máy chủ bản quyền mỗi 2 giờ: khi Nam Linh cấp hoặc gia hạn bản quyền cho mã máy này, phần mềm tự kích hoạt, không cần gửi mã. Chỉ gửi số bản quyền, mã máy, phiên bản; không gửi dữ liệu tài sản."));

        var update = UiKit.Button("Kiểm tra cập nhật");
        update.HorizontalAlignment = HorizontalAlignment.Left;
        update.Click += async (_, _) =>
        {
            update.IsEnabled = false;
            try
            {
                if (await Updater.CheckManuallyAsync(this))
                    Application.Current.Shutdown();
            }
            finally { update.IsEnabled = true; }
        };
        _settingsPanel.Children.Add(new TextBlock { Text = "Phiên bản và cập nhật", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        _settingsPanel.Children.Add(UiKit.Form(
            ("Máy này", new TextBlock { Text = Updater.CurrentVersion }),
            ("Máy chủ", new TextBlock { Text = string.IsNullOrEmpty(_serverVersion) ? "chưa rõ (bản cũ)" : _serverVersion })));
        _settingsPanel.Children.Add(update);
        _settingsPanel.Children.Add(UiKit.Hint("Phần mềm tự kiểm tra bản mới mỗi lần mở. Cập nhật máy chủ trước, sau đó các máy trạm. Dữ liệu tài sản được giữ nguyên khi cập nhật."));

        if (settings is null) return;
        var dep = new TextBox { Text = settings.DepMonths, Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
        var war = new TextBox { Text = settings.WarrantyDays, Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
        var tra = new TextBox { Text = settings.TransferDays, Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
        var thr = new TextBox { Text = settings.Threshold, Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var t in new[] { dep, war, tra, thr }) t.IsReadOnly = !_isAdmin;
        var save = UiKit.Button("Lưu cài đặt cảnh báo");
        save.HorizontalAlignment = HorizontalAlignment.Left;
        save.IsEnabled = _isAdmin;
        save.Click += async (_, _) =>
        {
            try
            {
                if (!int.TryParse(dep.Text, out var d) || !int.TryParse(war.Text, out var w) || !int.TryParse(tra.Text, out var t)
                    || !decimal.TryParse(thr.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var th))
                    throw new ApiException("Nhập số nguyên cho các ô cài đặt.");
                await _api.PutAsync("/api/admin/settings/alerts", new { depreciationWarnMonths = d, warrantyWarnDays = w, transferOverdueDays = t, fixedAssetThreshold = th });
                await LoadAlertsAsync();
                MessageBox.Show(this, "Đã lưu cài đặt cảnh báo.", "Cài đặt");
            }
            catch (ApiException ex) { ShowError(ex.Message); }
        };
        _settingsPanel.Children.Add(new TextBlock { Text = "Ngưỡng cảnh báo", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 8) });
        _settingsPanel.Children.Add(UiKit.Form(
            ("Báo trước khi hết khấu hao (tháng)", dep),
            ("Báo trước khi hết bảo hành (ngày)", war),
            ("Phiếu đang chuyển quá (ngày)", tra),
            ("Ngưỡng tài sản cố định (đồng)", thr)));
        _settingsPanel.Children.Add(save);
    }
}
