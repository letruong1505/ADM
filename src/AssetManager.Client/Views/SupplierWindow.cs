using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>Thêm hoặc sửa nhà cung cấp, đơn vị bảo hành và thông tin liên hệ.</summary>
internal static class SupplierWindow
{
    public static bool Edit(Window owner, ApiClient api, SupplierRow? existing)
    {
        var dlg = UiKit.Dialog(owner, existing is null ? "Thêm nhà cung cấp" : "Sửa nhà cung cấp", 520);
        var name = new TextBox { Text = existing?.Name ?? string.Empty };
        var tax = new TextBox { Text = existing?.TaxCode ?? string.Empty };
        var contact = new TextBox { Text = existing?.ContactName ?? string.Empty };
        var phone = new TextBox { Text = existing?.Phone ?? string.Empty };
        var zalo = new TextBox { Text = existing?.Zalo ?? string.Empty };
        var email = new TextBox { Text = existing?.Email ?? string.Empty };
        var address = new TextBox { Text = existing?.Address ?? string.Empty };
        var note = new TextBox { Text = existing?.Note ?? string.Empty, AcceptsReturn = true, Height = 50, TextWrapping = TextWrapping.Wrap };
        var active = new CheckBox { Content = "Đang giao dịch", IsChecked = existing?.IsActive ?? true };
        var error = UiKit.Error();
        var ok = UiKit.Button("Lưu", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        ok.Click += async (_, _) =>
        {
            try
            {
                var body = new
                {
                    name = name.Text.Trim(), taxCode = tax.Text.Trim(), address = address.Text.Trim(), contactName = contact.Text.Trim(),
                    phone = phone.Text.Trim(), zalo = zalo.Text.Trim(), email = email.Text.Trim(), note = note.Text.Trim(),
                    isActive = active.IsChecked == true
                };
                if (existing is null) await api.PostAsync("/api/suppliers", body);
                else await api.PutAsync($"/api/suppliers/{existing.Id}", body);
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Form(("Tên", name), ("Mã số thuế", tax), ("Người liên hệ", contact), ("Điện thoại", phone), ("Zalo", zalo),
                    ("Email", email), ("Địa chỉ", address), ("Ghi chú", note), ("", active)),
                error,
                UiKit.Buttons(ok, cancel)
            }
        };
        return dlg.ShowDialog() == true;
    }
}
