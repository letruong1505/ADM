namespace AssetManager.Client.Views;

/// <summary>Hộp nhập một dòng chữ. Trả về null nếu người dùng bấm Hủy.</summary>
public sealed class PromptWindow : Window
{
    private readonly TextBox _input;

    private PromptWindow(string title, string label)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _input = new TextBox { Margin = new Thickness(0, 0, 0, 12), AcceptsReturn = true, Height = 60, TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Content = "Đồng ý", IsDefault = true, Height = 30, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 4, 12, 4) };
        var cancel = new Button { Content = "Hủy", IsCancel = true, Height = 30, Padding = new Thickness(12, 4, 12, 4) };
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_input.Text))
            {
                MessageBox.Show(this, "Nội dung không được để trống.", "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        };

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) },
                _input,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } }
            }
        };
    }

    public static string? Ask(Window owner, string title, string label)
    {
        var window = new PromptWindow(title, label) { Owner = owner };
        return window.ShowDialog() == true ? window._input.Text.Trim() : null;
    }
}
