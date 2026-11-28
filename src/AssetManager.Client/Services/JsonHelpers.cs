namespace AssetManager.Client.Services;

/// <summary>Đọc trường JSON an toàn. Giá trị rỗng trả về chuỗi rỗng hoặc null.</summary>
public static class JsonHelpers
{
    public static string Str(this JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return string.Empty;
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
    }

    public static Guid? GuidOrNull(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        Guid.TryParse(value.GetString(), out var id)
            ? id
            : null;

    public static Guid GetGuid(this JsonElement element, string name) => element.GuidOrNull(name) ?? Guid.Empty;

    public static DateOnly? DateOrNull(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        DateOnly.TryParse(value.GetString(), out var date)
            ? date
            : null;
}
