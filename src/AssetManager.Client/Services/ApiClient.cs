using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace AssetManager.Client.Services;

/// <summary>Lỗi nghiệp vụ hoặc lỗi kết nối, nội dung là thông báo hiển thị cho người dùng.</summary>
public sealed class ApiException(string message) : Exception(message);

/// <summary>Gọi API LAN. Token chỉ giữ trong bộ nhớ, không ghi ra đĩa.</summary>
public sealed class ApiClient
{
    private static readonly JsonSerializerOptions Options = CreateOptions();
    private readonly HttpClient _http;

    public ApiClient(string baseUrl)
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(30) };
    }

    public string? Token { get; set; }

    public Task<JsonElement> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null);

    public Task<JsonElement> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);

    public Task<JsonElement> PutAsync(string path, object? body = null) => SendAsync(HttpMethod.Put, path, body);

    public Task<JsonElement> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path, null);

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        if (Token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: Options);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request);
        }
        catch (HttpRequestException)
        {
            throw new ApiException("Không kết nối được máy chủ. Kiểm tra địa chỉ máy chủ và mạng LAN.");
        }
        catch (TaskCanceledException)
        {
            throw new ApiException("Máy chủ phản hồi quá chậm. Thử lại sau.");
        }

        var text = await response.Content.ReadAsStringAsync();
        if (response.IsSuccessStatusCode)
        {
            if (response.StatusCode == HttpStatusCode.NoContent || string.IsNullOrWhiteSpace(text))
                return default;
            return JsonDocument.Parse(text).RootElement.Clone();
        }

        var message = $"Lỗi {(int)response.StatusCode}.";
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("error", out var error) && error.GetString() is { } s)
                message = s;
        }
        catch (JsonException)
        {
            // Phản hồi không phải JSON: giữ thông báo mặc định.
        }
        throw new ApiException(message);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
