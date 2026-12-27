using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Thêm hoặc sửa chi nhánh. Ô Tỉnh chọn trong danh sách tỉnh đã có; nút + bên cạnh tạo tỉnh mới tại chỗ.
/// Sau khi thêm, vào cây đơn vị để thêm tầng, phòng và gán thiết bị.
/// </summary>
public sealed class BranchWindow : Window
{
    private readonly ApiClient _api;
    private readonly BranchInfo? _existing;
    private readonly ComboBox _province = new() { MinWidth = 240 };
    private readonly TextBox _code = new();
    private readonly TextBox _name = new();
    private readonly TextBox _address = new();
    private readonly TextBox _manager = new();
    private readonly TextBlock _error = UiKit.Error();

    public bool ProvincesChanged { get; private set; }

    public BranchWindow(ApiClient api, OrgData org, BranchInfo? existing)
    {
        _api = api;
        _existing = existing;
        Title = existing is null ? "Thêm chi nhánh" : "Sửa chi nhánh";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var plus = new Button { Content = "+", Width = 32, Height = 26, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Tạo tỉnh mới" };
        plus.Click += async (_, _) => await AddProvinceAsync();
        var provinceRow = new DockPanel();
        DockPanel.SetDock(plus, Dock.Right);
        provinceRow.Children.Add(plus);
        provinceRow.Children.Add(_province);

        Loaded += async (_, _) => await LoadProvincesAsync(existing?.ProvinceId);

        var save = UiKit.Button("Lưu", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        save.Click += async (_, _) => await SaveAsync();

        if (existing is not null)
        {
            _code.Text = existing.Code;
            _code.IsReadOnly = true;
            _name.Text = existing.Name;
            _address.Text = existing.Address;
            _manager.Text = existing.ManagerName;
        }

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Hint("Chọn tỉnh có sẵn, hoặc bấm + để tạo tỉnh mới. Mã chi nhánh ngắn, không dấu, ví dụ LV01."),
                UiKit.Form(("Tỉnh", provinceRow), ("Mã chi nhánh", _code), ("Tên chi nhánh", _name), ("Địa chỉ", _address), ("Quản lý chi nhánh", _manager)),
                _error,
                UiKit.Buttons(save, cancel)
            }
        };
    }

    private async Task LoadProvincesAsync(Guid? select)
    {
        try
        {
            var items = (await _api.GetAsync("/api/provinces")).EnumerateArray()
                .Select(p => new Item<Guid>(p.GetGuid("id"), $"{p.Str("name")} ({p.Str("code")})")).ToList();
            _province.ItemsSource = items;
            if (select is { } id) UiKit.SelectValue(_province, id);
            else if (items.Count == 1) _province.SelectedIndex = 0;
        }
        catch (ApiException ex)
        {
            _error.Text = ex.Message;
        }
    }

    private async Task AddProvinceAsync()
    {
        var dlg = UiKit.Dialog(this, "Tạo tỉnh mới", 380);
        var code = new TextBox();
        var name = new TextBox();
        var error = UiKit.Error();
        var ok = UiKit.Button("Tạo", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        Guid? created = null;
        ok.Click += async (_, _) =>
        {
            try
            {
                var r = await _api.PostAsync("/api/admin/provinces", new { code = code.Text.Trim(), name = name.Text.Trim() });
                created = r.GetGuid("id");
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { UiKit.Form(("Mã tỉnh (ví dụ DN)", code), ("Tên tỉnh", name)), error, UiKit.Buttons(ok, cancel) }
        };
        if (dlg.ShowDialog() == true && created is { } id)
        {
            ProvincesChanged = true;
            await LoadProvincesAsync(id);
        }
    }

    private async Task SaveAsync()
    {
        _error.Text = string.Empty;
        try
        {
            var provinceId = (_province.SelectedItem as Item<Guid>)?.Value;
            if (provinceId is null)
                throw new ApiException("Chọn tỉnh, hoặc bấm + để tạo tỉnh mới.");
            if (_existing is null)
                await _api.PostAsync("/api/admin/branches", new
                {
                    code = _code.Text.Trim(), name = _name.Text.Trim(), provinceId, address = _address.Text.Trim(), managerName = _manager.Text.Trim()
                });
            else
                await _api.PutAsync($"/api/admin/branches/{_existing.Id}", new
                {
                    name = _name.Text.Trim(), provinceId, address = _address.Text.Trim(), managerName = _manager.Text.Trim()
                });
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            _error.Text = ex.Message;
        }
    }
}
