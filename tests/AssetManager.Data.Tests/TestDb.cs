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

    internal string RawRows(string sql)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            var values = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
                values[i] = $"{reader.GetName(i)}={reader.GetValue(i)}";
            rows.Add(string.Join(", ", values));
        }
        return string.Join(" | ", rows);
    }

    public void Dispose() => _connection.Dispose();
}
