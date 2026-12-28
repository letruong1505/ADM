using AssetManager.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AssetManager.Api.Tests;

/// <summary>
/// Máy chủ API thật với SQLite trong bộ nhớ dùng chung (shared cache).
/// Kết nối giữ sống suốt vòng đời factory để dữ liệu không bị xóa giữa các yêu cầu.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString = $"Data Source=file:apitest{Guid.NewGuid():N}?mode=memory&cache=shared";
    private SqliteConnection? _keepAlive;
    private readonly IDictionary<string, string?> _settings;

    private readonly Action<IServiceCollection>? _services;
    private readonly string _keysPath = Path.Combine(Path.GetTempPath(), "adm-test-keys-" + Guid.NewGuid().ToString("N"));

    public ApiFactory(IDictionary<string, string?>? settings = null, Action<IServiceCollection>? services = null)
    {
        _settings = settings ?? new Dictionary<string, string?>();
        _services = services;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("AssetManager:SqliteConnection", _connectionString);
        builder.UseSetting("DataProtection:KeysPath", _keysPath);
        if (_services is not null)
            builder.ConfigureServices(_services);
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);
    }

    public async Task EnsureDatabaseAsync()
    {
        _keepAlive ??= new SqliteConnection(_connectionString);
        await _keepAlive.OpenAsync();

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreatedAsync();
    }

    protected override void Dispose(bool disposing)
    {
        _keepAlive?.Dispose();
        base.Dispose(disposing);
    }
}
