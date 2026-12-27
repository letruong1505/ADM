using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>Các hàm dựng giao diện dùng chung cho cửa sổ tạo bằng mã.</summary>
internal static class UiKit
{
    public static Window Dialog(Window? owner, string title, double width)
    {
        return new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Owner = owner
        };
    }

    /// <summary>Lưới hai cột: nhãn bên trái, ô nhập bên phải.</summary>
    public static Grid Form(params (string Label, UIElement Control)[] rows)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = rows[i].Label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(label, i);
            grid.Children.Add(label);
            if (rows[i].Control is FrameworkElement fe)
                fe.Margin = new Thickness(0, 3, 0, 3);
            Grid.SetRow(rows[i].Control, i);
            Grid.SetColumn(rows[i].Control, 1);
            grid.Children.Add(rows[i].Control);
        }
        return grid;
    }

    public static StackPanel Buttons(params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var b in buttons) panel.Children.Add(b);
        return panel;
    }

    public static Button Button(string text, bool isDefault = false, bool isCancel = false) =>
        new() { Content = text, IsDefault = isDefault, IsCancel = isCancel, MinWidth = 90, Height = 30 };

    public static TextBlock Error() => new() { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };

    public static TextBlock Hint(string text) => new()
    {
        Text = text, Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
    };

    public static void SelectValue<T>(ComboBox box, T value)
    {
        foreach (var item in box.Items)
            if (item is Item<T> it && EqualityComparer<T>.Default.Equals(it.Value, value))
            {
                box.SelectedItem = item;
                return;
            }
    }
}

/// <summary>Hộp chọn tầng/phòng trong một chi nhánh.</summary>
internal static class LocationPicker
{
    public static Item<Guid?>? Pick(Window owner, OrgData org, Guid branchId)
    {
        var dlg = UiKit.Dialog(owner, "Gán tầng/phòng", 420);
        var box = new ComboBox { ItemsSource = org.LocationChoices(branchId), SelectedIndex = 0 };
        var ok = UiKit.Button("Đồng ý", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Hint("Chọn tầng/phòng trong chi nhánh đang giữ thiết bị. Chuyển sang chi nhánh khác thì lập phiếu điều chuyển."),
                box,
                UiKit.Buttons(ok, cancel)
            }
        };
        return dlg.ShowDialog() == true ? box.SelectedItem as Item<Guid?> : null;
    }
}
