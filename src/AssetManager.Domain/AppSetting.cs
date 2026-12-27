namespace AssetManager.Domain;

/// <summary>Cài đặt dạng khóa - giá trị lưu trong cơ sở dữ liệu (ngưỡng cảnh báo, trạng thái bản quyền).</summary>
public sealed class AppSetting
{
    private AppSetting()
    {
        Key = string.Empty;
        Value = string.Empty;
    }

    public AppSetting(string key, string value)
    {
        Key = key;
        Value = value;
    }

    public string Key { get; }
    public string Value { get; set; }
}
