using Crm.Api.Activities;
using Crm.Migrator;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class BackfillTests(SqlServerFixture sql)
{
    private const string DeliveryRows = "SELECT COUNT(*) FROM dbo.crmActivityDelivery";

    [Fact]
    public async Task Running_the_backfill_again_changes_nothing_and_verify_passes()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        await Seeder.SeedLegacyDataAsync(db, activityCount: 10_000);
        var backfill = new Backfill(db) { BatchSize = 1000, PauseBetweenBatches = TimeSpan.Zero };

        await backfill.RunAsync();
        Assert.Equal(20_000, await TestData.CountAsync(db, DeliveryRows));
        await backfill.RunAsync();
        await using (var connection = new SqlConnection(db))
            await connection.ExecuteAsync("DELETE FROM dbo.migBackfillCheckpoint");
        await backfill.RunAsync();

        Assert.Equal(20_000, await TestData.CountAsync(db, DeliveryRows));
        Assert.True((await Verifier.RunAsync(db)).IsOk);
    }

    [Fact]
    public async Task Backfill_resumes_after_interruption()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        await Seeder.SeedLegacyDataAsync(db, activityCount: 5_000);

        await new Backfill(db) { BatchSize = 1000, PauseBetweenBatches = TimeSpan.Zero }.RunAsync();
        await using (var connection = new SqlConnection(db))
        {
            await connection.ExecuteAsync("DELETE FROM dbo.crmActivityDelivery WHERE ActivityId > 2000");
            await connection.ExecuteAsync("UPDATE dbo.migBackfillCheckpoint SET LastId = 2000");
        }

        await new Backfill(db) { BatchSize = 1000, PauseBetweenBatches = TimeSpan.Zero }.RunAsync();

        Assert.Equal(10_000, await TestData.CountAsync(db, DeliveryRows));
        Assert.True((await Verifier.RunAsync(db)).IsOk);
    }

    [Fact]
    public async Task Backfill_and_new_registrations_at_the_same_time_do_not_conflict()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        await Seeder.SeedLegacyDataAsync(db, activityCount: 20_000);
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);
        var service = new ActivityService(db);

        var backfillTask = new Backfill(db) { BatchSize = 1000, PauseBetweenBatches = TimeSpan.FromMilliseconds(5) }.RunAsync();
        var trafficTask = Task.WhenAll(Enumerable.Range(0, 200).Select(i =>
            service.RegisterAsync(1, new RegisterActivityRequest(contactId, $"New activity {i}", $"key-{i}"))));
        await Task.WhenAll(backfillTask, trafficTask);

        Assert.Equal(40_400, await TestData.CountAsync(db, DeliveryRows));
        Assert.True((await Verifier.RunAsync(db)).IsOk);
    }
}
