using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Thêm thiết bị hoặc sửa thông tin chi tiết. Mã để trống thì máy chủ tự sinh dạng NHÓM-NĂM-SỐ.
/// Khi sửa: chi nhánh, mã, nguyên giá và khấu hao giữ nguyên (đã ghi sổ); sửa được nhóm, serial, nhà cung cấp, bảo hành.
/// </summary>
public sealed class AssetEditWindow : Window
{
    private const decimal FixedAssetThreshold = 30_000_000m;

    private readonly ApiClient _api;
    private readonly OrgData _org;
    private readonly JsonElement? _existing;

    private readonly ComboBox _branch = new();
    private readonly ComboBox _location = new();
    private readonly ComboBox _category = new();
    private readonly TextBox _code = new();
    private readonly TextBox _name = new();
    private readonly ComboBox _kind = new();
    private readonly TextBox _cost = new();
    private readonly TextBox _life = new();
    private readonly DatePicker _start = new();
    private readonly TextBox _model = new();
    private readonly TextBox _serial = new();
    private readonly TextBox _quantity = new() { Text = "1" };
    private readonly ComboBox _supplier = new();
    private readonly ComboBox _warrantySupplier = new();
    private readonly TextBox _invoice = new();
    private readonly DatePicker _purchase = new();
    private readonly TextBox _warrantyMonths = new() { Text = "12" };
    private readonly TextBox _note = new() { AcceptsReturn = true, Height = 50, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _error = UiKit.Error();

    public string? CreatedCode { get; private set; }
    public string CreatedName { get; private set; } = string.Empty;

    public AssetEditWindow(ApiClient api, OrgData org, IReadOnlyList<Item<Guid>> suppliers, IReadOnlyList<Item<string>> categories, JsonElement? existing)
    {
        _api = api;
        _org = org;
        _existing = existing;
        Title = existing is null ? "Thêm thiết bị" : "Sửa chi tiết thiết bị";
        Width = 620;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _branch.ItemsSource = org.Branches.Select(b => new Item<Guid>(b.Id, org.BranchLabel(b))).ToList();
        _branch.SelectionChanged += (_, _) => LoadLocations();
        _category.ItemsSource = categories;
        _kind.ItemsSource = new[] { new Item<string>("FixedAsset", "Tài sản cố định (khấu hao)"), new Item<string>("Tool", "Công cụ dụng cụ (phân bổ ≤ 36 tháng)") };
        _kind.SelectedIndex = 0;
        var supplierItems = new List<Item<Guid?>> { new(null, "(Không chọn)") };
        supplierItems.AddRange(suppliers.Select(s => new Item<Guid?>(s.Value, s.Text)));
        _supplier.ItemsSource = supplierItems;
        _warrantySupplier.ItemsSource = supplierItems.Select(s => s.Value is null ? new Item<Guid?>(null, "(Giống nhà cung cấp)") : s).ToList();
        _supplier.SelectedIndex = 0;
        _warrantySupplier.SelectedIndex = 0;
        _start.SelectedDate = DateTime.Today;
        _purchase.SelectedDate = DateTime.Today;
        // Gợi ý loại kế toán theo nguyên giá: từ 30 triệu là tài sản cố định (Thông tư 45/2013).
        _cost.LostFocus += (_, _) =>
        {
            if (_existing is null && TryMoney(_cost.Text, out var c))
            {
                _kind.SelectedIndex = c >= FixedAssetThreshold ? 0 : 1;
                if (string.IsNullOrWhiteSpace(_life.Text))
                    _life.Text = c >= FixedAssetThreshold ? "60" : "24";
            }
        };

        var save = UiKit.Button(existing is null ? "Lưu" : "Lưu thay đổi", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        save.Click += async (_, _) => await SaveAsync();

        var codeHint = existing is null ? "Mã (để trống: tự sinh theo nhóm, ví dụ AT-26-00001)" : "Mã";
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 760,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
                {
                    UiKit.Form(
                        ("Chi nhánh", _branch),
                        ("Tầng/phòng", _location),
                        ("Nhóm thiết bị", _category),
                        (codeHint, _code),
                        ("Tên thiết bị", _name),
                        ("Số lượng (đồ theo lô)", _quantity),
                        ("Nguyên giá (đồng)", _cost),
                        ("Loại kế toán", _kind),
                        ("Thời gian khấu hao/phân bổ (tháng)", _life),
                        ("Bắt đầu khấu hao từ", _start),
                        ("Model", _model),
                        ("Serial", _serial),
                        ("Nhà cung cấp", _supplier),
                        ("Số hóa đơn", _invoice),
                        ("Ngày mua", _purchase),
                        ("Bảo hành (tháng)", _warrantyMonths),
                        ("Đơn vị bảo hành", _warrantySupplier),
                        ("Ghi chú", _note)),
                    _error,
                    UiKit.Buttons(save, cancel)
                }
            }
        };

        if (existing is { } e) Fill(e);
        else if (_branch.Items.Count > 0) _branch.SelectedIndex = 0;
    }

    private void LoadLocations()
    {
        if (_branch.SelectedItem is Item<Guid> b)
        {
            _location.ItemsSource = _org.LocationChoices(b.Value);
            _location.SelectedIndex = 0;
        }
    }

    private void Fill(JsonElement e)
    {
        UiKit.SelectValue(_branch, e.GetGuid("currentBranchId"));
        LoadLocations();
        UiKit.SelectValue<Guid?>(_location, e.GuidOrNull("departmentId"));
        UiKit.SelectValue(_category, e.Str("category"));
        _code.Text = e.Str("code");
        _name.Text = e.Str("name");
        _cost.Text = e.Str("cost");
        _life.Text = e.Str("usefulLifeMonths");
        _start.SelectedDate = e.DateOrNull("depreciationStart")?.ToDateTime(TimeOnly.MinValue);
        UiKit.SelectValue(_kind, e.Str("accountingKind"));
        _model.Text = e.Str("model");
        _serial.Text = e.Str("serialNumber");
        _quantity.Text = e.Str("quantity");
        UiKit.SelectValue<Guid?>(_supplier, e.GuidOrNull("supplierId"));
        UiKit.SelectValue<Guid?>(_warrantySupplier, e.GuidOrNull("warrantySupplierId"));
        _invoice.Text = e.Str("invoiceNumber");
        _purchase.SelectedDate = e.DateOrNull("purchaseDate")?.ToDateTime(TimeOnly.MinValue);
        _warrantyMonths.Text = e.Str("warrantyMonths");
        _note.Text = e.Str("note");

        // Các trường đã ghi sổ không sửa ở đây.
        _branch.IsEnabled = false;
        _location.IsEnabled = false;
        _code.IsReadOnly = true;
        _name.IsReadOnly = true;
        _cost.IsReadOnly = true;
        _life.IsReadOnly = true;
        _start.IsEnabled = false;
    }

    private static bool TryMoney(string text, out decimal value)
    {
        var clean = new string(text.Where(char.IsDigit).ToArray());
        return decimal.TryParse(clean, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private async Task SaveAsync()
    {
        _error.Text = string.Empty;
        try
        {
            if (!int.TryParse(_quantity.Text.Trim(), out var qty) || qty < 1)
                throw new ApiException("Số lượng phải là số nguyên từ 1.");
            var warranty = 0;
            if (!string.IsNullOrWhiteSpace(_warrantyMonths.Text) && (!int.TryParse(_warrantyMonths.Text.Trim(), out warranty) || warranty < 0))
                throw new ApiException("Số tháng bảo hành không hợp lệ.");
            var details = new
            {
                category = (_category.SelectedItem as Item<string>)?.Value,
                accountingKind = (_kind.SelectedItem as Item<string>)?.Value ?? "FixedAsset",
                model = _model.Text.Trim(),
                serialNumber = _serial.Text.Trim(),
                quantity = qty,
                supplierId = (_supplier.SelectedItem as Item<Guid?>)?.Value,
                warrantySupplierId = (_warrantySupplier.SelectedItem as Item<Guid?>)?.Value,
                invoiceNumber = _invoice.Text.Trim(),
                purchaseDate = _purchase.SelectedDate is DateTime p ? DateOnly.FromDateTime(p) : (DateOnly?)null,
                warrantyMonths = warranty,
                warrantyStart = (DateOnly?)null,
                note = _note.Text.Trim()
            };

            if (_existing is { } e)
            {
                await _api.PutAsync($"/api/assets/{e.GetGuid("id")}/details", details);
                DialogResult = true;
                return;
            }

            if (_branch.SelectedItem is not Item<Guid> branch)
                throw new ApiException("Chọn chi nhánh.");
            if (string.IsNullOrWhiteSpace(_name.Text))
                throw new ApiException("Nhập tên thiết bị.");
            if (!TryMoney(_cost.Text, out var cost) || cost <= 0)
                throw new ApiException("Nguyên giá không hợp lệ (chỉ nhập số, ví dụ 45000000).");
            if (!int.TryParse(_life.Text.Trim(), out var life) || life <= 0)
                throw new ApiException("Thời gian khấu hao/phân bổ phải là số tháng.");
            if (_start.SelectedDate is not DateTime start)
                throw new ApiException("Chọn ngày bắt đầu khấu hao.");
            if (string.IsNullOrWhiteSpace(_code.Text) && details.category is null)
                throw new ApiException("Chọn nhóm thiết bị để phần mềm tự sinh mã, hoặc tự nhập mã.");

            var created = await _api.PostAsync("/api/assets", new
            {
                code = string.IsNullOrWhiteSpace(_code.Text) ? null : _code.Text.Trim(),
                name = _name.Text.Trim(),
                ownerBranchId = branch.Value,
                cost,
                usefulLifeMonths = life,
                depreciationStart = DateOnly.FromDateTime(start),
                departmentId = (_location.SelectedItem as Item<Guid?>)?.Value,
                details
            });
            CreatedCode = created.Str("code");
            CreatedName = created.Str("name");
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            _error.Text = ex.Message;
        }
    }
}
