
using DevOpsLab.Infrastructure.Persistence;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Testcontainers.MsSql;
using Xunit;

namespace DevOpsLab.IntegrationTests.Infrastructure;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static string CreatePassword()
    {
        return $"Aa1!{Convert.ToHexString(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(24))}";
    }

    private readonly MsSqlContainer _database = new MsSqlBuilder(
        "mcr.microsoft.com/mssql/server:2022-latest")
        .WithPassword(CreatePassword())
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
            "/opt/mssql-tools18/bin/sqlcmd", "-C", "-Q", "SELECT 1"))
        .WithCleanUp(true)
        .Build();

    public async Task InitializeAsync()
    {
        await _database.StartAsync();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var loggerFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
        await DatabaseSeeder.SeedAsync(db, loggerFactory.CreateLogger("TestSeed"));
    }

    public new async Task DisposeAsync()
    {
        await _database.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Production);

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] =
                        "Server=localhost;Database=DevOpsLab;Integrated Security=True;TrustServerCertificate=True"
                });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(_database.GetConnectionString()));
        });
    }
}
