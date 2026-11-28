using AssetManager.Data;
using AssetManager.Data.Auditing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data.Tests;

/// <summary>
/// Cơ sở dữ liệu SQLite trong bộ nhớ dùng chung một kết nối, nên mỗi AppDbContext mới
/// vẫn thấy dữ liệu đã lưu nhưng không giữ trạng thái theo dõi cũ (giống nạp lại từ đầu).
/// </summary>
internal sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    public ICurrentUser? CurrentUser { get; init; }

    public TestDb()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

        using var setup = Create();
        setup.Database.EnsureCreated();
    }

    public AppDbContext Create() => new(_options, CurrentUser);

    public void Dispose() => _connection.Dispose();
}
