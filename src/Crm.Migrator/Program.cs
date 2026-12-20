using Crm.Migrator;
using Dapper;
using Microsoft.Data.SqlClient;

var connectionString = Environment.GetEnvironmentVariable("CRM_CONNECTION")
    ?? "Server=localhost,1433;Database=Crm;User Id=sa;Password=Your_strong_Passw0rd;TrustServerCertificate=True";
var dbFolder = Path.Combine(AppContext.BaseDirectory, "db");
var command = args.FirstOrDefault() ?? "help";

switch (command)
{
    case "migrate":
        await MigrationRunner.EnsureDatabaseAsync(connectionString);
        await MigrationRunner.RunFolderAsync(connectionString, Path.Combine(dbFolder, "migrations"), Console.WriteLine);
        Console.WriteLine("Migrations done.");
        return 0;

    case "backfill":
    case "backfill-restart":
        var backfill = new Backfill(connectionString, Console.WriteLine)
        {
            BatchSize = args.Length > 1 ? int.Parse(args[1]) : 2000,
        };
        if (command == "backfill-restart")
            await backfill.ResetCheckpointAsync();
        await backfill.RunAsync();
        Console.WriteLine("Backfill done. Run `verify` next.");
        return 0;

    case "verify":
        var result = await Verifier.RunAsync(connectionString);
        Console.WriteLine($"Activities without delivery rows : {result.ActivitiesWithoutDeliveryRows}");
        Console.WriteLine($"Old/new status mismatches        : {result.OldAndNewStatusMismatches}");
        Console.WriteLine(result.IsOk ? "OK" : "NOT OK - run the backfill again and check the logs");
        return result.IsOk ? 0 : 1;

    case "retry-failed":
        await using (var connection = new SqlConnection(connectionString))
        {
            var count = await connection.ExecuteAsync(
                "UPDATE dbo.crmActivityDelivery SET Status = 'Pending', Attempts = 0, NextAttemptAt = SYSUTCDATETIME() WHERE Status = 'Failed'");
            Console.WriteLine($"{count} failed deliveries queued again.");
        }
        return 0;

    case "contract":
        await MigrationRunner.RunFolderAsync(connectionString, Path.Combine(dbFolder, "contract"), Console.WriteLine);
        Console.WriteLine("Old columns dropped.");
        return 0;

    case "seed":
        await Seeder.SeedLegacyDataAsync(connectionString, args.Length > 1 ? int.Parse(args[1]) : 100_000);
        Console.WriteLine("Seed done.");
        return 0;

    default:
        Console.WriteLine("Commands: migrate | backfill [batchSize] | backfill-restart | verify | retry-failed | contract | seed [count]");
        return 1;
}
