using Crm.Migrator;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Crm.Tests;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var builder = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "test_" + Guid.NewGuid().ToString("N"),
        };
        var connectionString = builder.ConnectionString;

        await MigrationRunner.EnsureDatabaseAsync(connectionString);
        await MigrationRunner.RunFolderAsync(connectionString, Path.Combine(AppContext.BaseDirectory, "db", "migrations"));
        return connectionString;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}
