using AssetManager.Api.Auth;
using AssetManager.Api.Endpoints;
using AssetManager.Data;
using AssetManager.Data.Auditing;
using Microsoft.AspNetCore.Authentication;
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
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<BranchScopeService>();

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

app.MapSetupEndpoints();
app.MapAuthEndpoints();
app.MapAdminEndpoints();
app.MapAssetEndpoints();
app.MapTransferEndpoints();
app.MapNotificationEndpoints();

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    await AssetManager.Data.DatabaseSetup.InitializeAsync(scope.ServiceProvider.GetRequiredService<AssetManager.Data.AppDbContext>());
}

app.Run();

public partial class Program { }
