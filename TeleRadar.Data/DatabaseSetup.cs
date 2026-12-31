using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TeleRadar.Data;

public static class DatabaseSetup
{
    /// <summary>Adds <see cref="AppDbContext"/> on the MS SQL database from <c>ConnectionStrings:Default</c>.</summary>
    public static IServiceCollection AddDatabase(this IServiceCollection services) =>
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            options.UseSqlServer(
                configuration.GetConnectionString("Default")
                    ?? throw new InvalidOperationException("Set ConnectionStrings:Default to the MS SQL database."),
                sql => sql
                    .EnableRetryOnFailure()
                    .UseCompatibilityLevel(configuration.GetValue("Database:CompatibilityLevel", 110))
                    .MigrationsHistoryTable(HistoryRepository.DefaultTableName, AppDbContext.Schema));
        });
}
