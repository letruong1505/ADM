using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class CreateTransferWindow : Window
{
    private readonly ApiClient _api;

    public CreateTransferWindow(ApiClient api)
    {
        InitializeComponent();
        _api = api;
        KindBox.ItemsSource = new[]
        {
            new Item<string>("Internal", "Nội bộ chi nhánh"),
            new Item<string>("CrossBranch", "Liên chi nhánh"),
            new Item<string>("CustodianChange", "Đổi người sử dụng")
        };
        KindBox.SelectedIndex = 1;
        EffectiveDatePicker.SelectedDate = DateTime.Today;
        ToBox.SelectionChanged += async (_, _) => await LoadDepartmentsAsync();
        Loaded += async (_, _) => await LoadBranchesAsync();
    }

    private async Task LoadBranchesAsync()
    {
        try
        {
            var branches = (await _api.GetAsync("/api/branches")).EnumerateArray()
                .Select(b => new Item<Guid>(b.GetGuid("id"), $"{b.Str("code")} - {b.Str("name")}"))
                .ToList();
            FromBox.ItemsSource = branches;
            ToBox.ItemsSource = branches;
            FromBox.SelectedIndex = 0;
            ToBox.SelectedIndex = branches.Count > 1 ? 1 : 0;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
        }
    }

    private async Task LoadDepartmentsAsync()
    {
        if (ToBox.SelectedItem is not Item<Guid> branch)
            return;
        try
        {
            var departments = (await _api.GetAsync($"/api/branches/{branch.Value}/departments")).EnumerateArray()
                .Select(d => new Item<Guid?>(d.GuidOrNull("id"), d.Str("name")))
                .Prepend(new Item<Guid?>(null, "— không chọn —"))
                .ToList();
            ToDepartmentBox.ItemsSource = departments;
            ToDepartmentBox.SelectedIndex = 0;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = string.Empty;
        try
        {
            if (KindBox.SelectedItem is not Item<string> kind)
                throw new ApiException("Chọn loại điều chuyển.");
            if (FromBox.SelectedItem is not Item<Guid> from || ToBox.SelectedItem is not Item<Guid> to)
                throw new ApiException("Chọn chi nhánh đi và chi nhánh đến.");
            if (EffectiveDatePicker.SelectedDate is not DateTime date)
                throw new ApiException("Chọn ngày hiệu lực.");

            var department = ToDepartmentBox.SelectedItem as Item<Guid?>;
            await _api.PostAsync("/api/transfers", new
            {
                number = NumberBox.Text.Trim(),
                kind = kind.Value,
                fromBranchId = from.Value,
                toBranchId = to.Value,
                toDepartmentId = department?.Value,
                reason = ReasonBox.Text.Trim(),
                effectiveDate = DateOnly.FromDateTime(date)
            });
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
        }
    }
}
