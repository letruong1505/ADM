using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

public partial class CreateAssetWindow : Window
{
    private readonly ApiClient _api;

    public CreateAssetWindow(ApiClient api)
    {
        InitializeComponent();
        _api = api;
        DepreciationStartPicker.SelectedDate = DateTime.Today;
        Loaded += async (_, _) => await LoadBranchesAsync();
    }

    private async Task LoadBranchesAsync()
    {
        try
        {
            var branches = await _api.GetAsync("/api/branches");
            BranchBox.ItemsSource = branches.EnumerateArray()
                .Select(b => new Item<Guid>(b.GetGuid("id"), $"{b.Str("code")} - {b.Str("name")}"))
                .ToList();
            BranchBox.SelectedIndex = 0;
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
            if (BranchBox.SelectedItem is not Item<Guid> branch)
                throw new ApiException("Chọn chi nhánh sở hữu.");
            if (!decimal.TryParse(CostBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var cost))
                throw new ApiException("Nguyên giá không hợp lệ.");
            if (!int.TryParse(LifeBox.Text, out var life))
                throw new ApiException("Thời gian khấu hao phải là số tháng.");
            if (DepreciationStartPicker.SelectedDate is not DateTime start)
                throw new ApiException("Chọn ngày bắt đầu khấu hao.");

            await _api.PostAsync("/api/assets", new
            {
                code = CodeBox.Text.Trim(),
                name = NameBox.Text.Trim(),
                ownerBranchId = branch.Value,
                cost,
                usefulLifeMonths = life,
                depreciationStart = DateOnly.FromDateTime(start)
            });
            DialogResult = true;
        }
        catch (ApiException ex)
        {
            ErrorText.Text = ex.Message;
        }
    }
}
