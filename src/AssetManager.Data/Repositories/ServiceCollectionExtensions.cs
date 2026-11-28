using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AssetManager.Data;

public static class ServiceCollectionExtensions
{
    /// <summary>Đăng ký DbContext SQL Server và các repository.</summary>
    public static IServiceCollection AddAssetManagerData(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString));
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<ITransferRepository, TransferRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        return services;
    }
}
