using AssetManager.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AssetManager.Data;

public static class ServiceCollectionExtensions
{
    /// <summary>Đăng ký DbContext SQL Server và các repository.</summary>
    public static IServiceCollection AddAssetManagerData(this IServiceCollection services, string connectionString) =>
        services.AddAssetManagerDataCore(o => o.UseSqlServer(connectionString));

    /// <summary>Chỉ dùng cho kiểm thử tích hợp.</summary>
    public static IServiceCollection AddAssetManagerDataSqlite(this IServiceCollection services, string connectionString) =>
        services.AddAssetManagerDataCore(o => o.UseSqlite(connectionString));

    private static IServiceCollection AddAssetManagerDataCore(this IServiceCollection services, Action<DbContextOptionsBuilder> configure)
    {
        services.AddDbContext<AppDbContext>(configure);
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<ITransferRepository, TransferRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<ICustodyRepository, CustodyRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        return services;
    }
}
