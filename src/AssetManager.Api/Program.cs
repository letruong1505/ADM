using AssetManager.Api.Auth;
using AssetManager.Api.Endpoints;
using AssetManager.Data;
using AssetManager.Data.Auditing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Khi cài như dịch vụ Windows thì chạy nền; chạy trực tiếp thì không ảnh hưởng.
builder.Host.UseWindowsService();

// Kiểm thử tích hợp đặt chuỗi SQLite trong bộ nhớ; ứng dụng thật dùng SQL Server.
var sqliteForTesting = builder.Configuration["AssetManager:SqliteConnection"];
if (!string.IsNullOrWhiteSpace(sqliteForTesting))
{
    builder.Services.AddAssetManagerDataSqlite(sqliteForTesting);
}
else
{
    var connectionString = builder.Configuration.GetConnectionString("AssetManager")
        ?? throw new InvalidOperationException("Thiếu chuỗi kết nối ConnectionStrings:AssetManager.");
    builder.Services.AddAssetManagerData(connectionString);
}

builder.Services.AddHttpContextAccessor();

// Khóa mã hóa mật khẩu email (Data Protection) lưu trên máy chủ; trên Windows được bảo vệ thêm bằng DPAPI cấp máy.
var keysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AssetManager", "keys");
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("AssetManager")
    .PersistKeysToFileSystem(Directory.CreateDirectory(keysPath));
if (OperatingSystem.IsWindows())
    dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
builder.Services.AddSingleton<AssetManager.Api.Email.IEmailSender, AssetManager.Api.Email.SmtpEmailSender>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<BranchScopeService>();

// Bản quyền: cấu hình trong mục "License" của appsettings.json; kiểm thử tự động tắt kiểm tra.
var licenseOptions = builder.Configuration.GetSection("License").Get<AssetManager.Api.Licensing.LicenseOptions>()
    ?? new AssetManager.Api.Licensing.LicenseOptions();
builder.Services.AddSingleton(licenseOptions);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AssetManager.Api.Licensing.LicenseService>();
builder.Services.AddHttpClient("license", c => c.Timeout = TimeSpan.FromSeconds(15));
if (!licenseOptions.Disabled && !builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<AssetManager.Api.Licensing.LicenseBackgroundService>();

builder.Services
    .AddAuthentication(SessionAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddAuthorization(Policies.Configure);

// Vai trò và các enum được gửi/nhận dưới dạng chuỗi, ví dụ "Accountant".
builder.Services.Configure<JsonOptions>(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AssetManager.Api.Licensing.LicenseWriteGuardMiddleware>();

app.MapSetupEndpoints();
app.MapAuthEndpoints();
app.MapOtpEndpoints();
app.MapAdminEndpoints();
app.MapAssetEndpoints();
app.MapTransferEndpoints();
app.MapMaintenanceEndpoints();
app.MapNotificationEndpoints();
app.MapOrgEndpoints();
app.MapSupplierEndpoints();
app.MapAlertEndpoints();
AssetManager.Api.Licensing.LicenseEndpoints.MapLicenseEndpoints(app);

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    await AssetManager.Data.DatabaseSetup.InitializeAsync(scope.ServiceProvider.GetRequiredService<AssetManager.Data.AppDbContext>());
}

app.Run();

public partial class Program { }
