using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Crm.Migrator;

public static class MigrationRunner
{
    private static readonly Regex GoSeparator = new(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public static async Task RunFolderAsync(string connectionString, string folder, Action<string>? log = null)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        foreach (var file in Directory.GetFiles(folder, "*.sql").Order())
        {
            log?.Invoke($"Running {Path.GetFileName(file)}");
            var batches = GoSeparator.Split(await File.ReadAllTextAsync(file))
                .Where(batch => !string.IsNullOrWhiteSpace(batch));

            foreach (var batch in batches)
            {
                await using var command = new SqlCommand(batch, connection) { CommandTimeout = 0 };
                await command.ExecuteNonQueryAsync();
            }
        }
    }

    public static async Task EnsureDatabaseAsync(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var databaseName = builder.InitialCatalog;
        builder.InitialCatalog = "master";

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            $"IF DB_ID(@Name) IS NULL CREATE DATABASE [{databaseName.Replace("]", "]]")}]", connection);
        command.Parameters.AddWithValue("@Name", databaseName);
        await command.ExecuteNonQueryAsync();
    }
}
