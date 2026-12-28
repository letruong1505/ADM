using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Kế toán trưởng tạo tài khoản hoặc phân quyền: vai trò và phạm vi (toàn bộ, theo tỉnh, theo chi nhánh).
/// </summary>
internal static class UserWindow
{
    private sealed record Choice(Guid Id, string Text)
    {
        public override string ToString() => Text;
    }

    public static bool Show(Window owner, ApiClient api, OrgData org, JsonElement? existing)
    {
        var isNew = existing is null;
        var dlg = UiKit.Dialog(owner, isNew ? "Thêm tài khoản" : $"Phân quyền: {existing!.Value.Str("username")}", 560);
        var fullName = new TextBox { Text = existing?.Str("fullName") ?? string.Empty, IsReadOnly = !isNew };
        var username = new TextBox { Text = existing?.Str("username") ?? string.Empty, IsReadOnly = !isNew };
        var email = new TextBox { Text = existing?.Str("email") ?? string.Empty, ToolTip = "Email nhận mã OTP khi quên mật khẩu" };
        var password = new TextBox();
        var role = new ComboBox
        {
            ItemsSource = new[]
            {
                new Item<string>("Accountant", "Kế toán"), new Item<string>("Director", "Giám đốc (chỉ xem toàn bộ)"),
                new Item<string>("BranchManager", "Quản lý chi nhánh (chỉ xem)"), new Item<string>("InventoryCounter", "Nhân viên kiểm kê (chỉ xem)")
            },
            SelectedIndex = 0
        };
        var all = new RadioButton { Content = "Toàn bộ (kế toán trưởng: quản trị tài khoản, đơn vị, bản quyền)", GroupName = "scope", Margin = new Thickness(0, 2, 0, 2) };
        var byProvince = new RadioButton { Content = "Theo tỉnh (thấy mọi chi nhánh trong tỉnh, kể cả mở sau)", GroupName = "scope", Margin = new Thickness(0, 2, 0, 2) };
        var byBranch = new RadioButton { Content = "Theo chi nhánh", GroupName = "scope", Margin = new Thickness(0, 2, 0, 2) };
        var provinces = new ListBox { SelectionMode = SelectionMode.Multiple, Height = 90, ItemsSource = org.Provinces.Select(p => new Choice(p.Id, p.Name)).ToList() };
        var branches = new ListBox { SelectionMode = SelectionMode.Multiple, Height = 110, ItemsSource = org.Branches.Select(b => new Choice(b.Id, org.BranchLabel(b))).ToList() };
        byProvince.IsChecked = true;

        if (existing is { } e)
        {
            UiKit.SelectValue(role, e.Str("role"));
            var isAll = e.TryGetProperty("allBranches", out var a) && a.ValueKind == JsonValueKind.True;
            var pIds = e.TryGetProperty("provinceIds", out var pi) ? pi.EnumerateArray().Select(x => x.GetGuid()).ToHashSet() : new HashSet<Guid>();
            var bIds = e.TryGetProperty("branchIds", out var bi) ? bi.EnumerateArray().Select(x => x.GetGuid()).ToHashSet() : new HashSet<Guid>();
            foreach (var item in provinces.Items.OfType<Choice>().Where(c => pIds.Contains(c.Id))) provinces.SelectedItems.Add(item);
            foreach (var item in branches.Items.OfType<Choice>().Where(c => bIds.Contains(c.Id))) branches.SelectedItems.Add(item);
            all.IsChecked = isAll;
            byProvince.IsChecked = !isAll && pIds.Count > 0;
            byBranch.IsChecked = !isAll && pIds.Count == 0;
        }

        void Sync()
        {
            provinces.IsEnabled = byProvince.IsChecked == true;
            branches.IsEnabled = byBranch.IsChecked == true;
        }
        all.Checked += (_, _) => Sync();
        byProvince.Checked += (_, _) => Sync();
        byBranch.Checked += (_, _) => Sync();
        Sync();

        var error = UiKit.Error();
        var ok = UiKit.Button("Lưu", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        ok.Click += async (_, _) =>
        {
            try
            {
                var roleValue = (role.SelectedItem as Item<string>)!.Value;
                var allBranches = all.IsChecked == true;
                var provinceIds = byProvince.IsChecked == true ? provinces.SelectedItems.OfType<Choice>().Select(c => c.Id).ToList() : new List<Guid>();
                var branchIds = byBranch.IsChecked == true ? branches.SelectedItems.OfType<Choice>().Select(c => c.Id).ToList() : new List<Guid>();
                if (isNew)
                {
                    var r = await api.PostAsync("/api/admin/users", new
                    {
                        fullName = fullName.Text.Trim(), username = username.Text.Trim(), email = email.Text.Trim(), role = roleValue,
                        allBranches, branchIds, provinceIds, temporaryPassword = password.Text
                    });
                    if (r.TryGetProperty("recoveryKey", out var rk) && rk.ValueKind == JsonValueKind.String)
                        new RecoveryKeyWindow(rk.GetString()!) { Owner = dlg }.ShowDialog();
                }
                else
                {
                    var id = existing!.Value.GetGuid("id");
                    if (email.Text.Trim() != existing.Value.Str("email"))
                        await api.PutAsync($"/api/admin/users/{id}/email", new { email = email.Text.Trim() });
                    await api.PutAsync($"/api/admin/users/{id}/access", new { role = roleValue, allBranches, branchIds, provinceIds });
                }
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };

        var scopePanel = new StackPanel { Children = { all, byProvince, provinces, byBranch, branches } };
        var form = isNew
            ? UiKit.Form(("Họ tên", fullName), ("Tên đăng nhập", username), ("Email (nhận mã OTP khi quên mật khẩu)", email),
                ("Mật khẩu tạm (≥ 12 ký tự, chữ hoa, thường, số, ký tự đặc biệt)", password), ("Vai trò", role), ("Phạm vi", scopePanel))
            : UiKit.Form(("Họ tên", fullName), ("Tên đăng nhập", username), ("Email (nhận mã OTP khi quên mật khẩu)", email), ("Vai trò", role), ("Phạm vi", scopePanel));
        dlg.Content = new StackPanel { Margin = new Thickness(20), Children = { form, error, UiKit.Buttons(ok, cancel) } };
        return dlg.ShowDialog() == true;
    }
}
