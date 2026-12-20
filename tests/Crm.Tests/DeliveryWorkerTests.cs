using Crm.Api.Activities;
using Crm.Worker;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crm.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class DeliveryWorkerTests(SqlServerFixture sql)
{
    [Fact]
    public async Task Registered_activity_is_delivered_by_the_worker()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);
        await new ActivityService(db).RegisterAsync(1, new RegisterActivityRequest(contactId, "Call", "key-1"));
        var worker = CreateWorker(db, "Notification", new NotificationHandler(db));

        var processed = await worker.RunOnceAsync();

        Assert.Equal(1, processed);
        Assert.Equal(1, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.crmNotification"));
        Assert.Equal(0, await worker.RunOnceAsync());
    }

    [Fact]
    public async Task Two_workers_never_claim_the_same_delivery()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);
        var service = new ActivityService(db);
        for (var i = 0; i < 100; i++)
            await service.RegisterAsync(1, new RegisterActivityRequest(contactId, $"Call {i}", $"key-{i}"));

        var workerA = CreateWorker(db, "Notification", new NotificationHandler(db));
        var workerB = CreateWorker(db, "Notification", new NotificationHandler(db));
        var claimed = new List<long>();

        while (true)
        {
            var batches = await Task.WhenAll(workerA.ClaimBatchAsync(), workerB.ClaimBatchAsync());
            if (batches.All(b => b.Count == 0))
                break;
            claimed.AddRange(batches.SelectMany(b => b).Select(job => job.ActivityId));
        }

        Assert.Equal(100, claimed.Count);
        Assert.Equal(100, claimed.Distinct().Count());
    }

    [Fact]
    public async Task A_failing_delivery_is_retried_and_then_marked_failed()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);
        await new ActivityService(db).RegisterAsync(1, new RegisterActivityRequest(contactId, "Call", "key-1"));
        var worker = CreateWorker(db, "Webhook", new FailingHandler());

        for (var attempt = 1; attempt <= DeliveryWorker.MaxAttempts; attempt++)
        {
            await MakeWebhookDueNowAsync(db);
            Assert.Equal(1, await worker.RunOnceAsync());
            Assert.Equal(attempt, await TestData.CountAsync(db, "SELECT Attempts FROM dbo.crmActivityDelivery WHERE Channel = 'Webhook'"));
        }

        Assert.Equal(1, await TestData.CountAsync(db,
            "SELECT COUNT(*) FROM dbo.crmActivityDelivery WHERE Channel = 'Webhook' AND Status = 'Failed'"));
        await MakeWebhookDueNowAsync(db);
        Assert.Equal(0, await worker.RunOnceAsync());
        Assert.Equal(1, await TestData.CountAsync(db,
            "SELECT COUNT(*) FROM dbo.crmActivityDelivery WHERE Channel = 'Notification' AND Status = 'Pending'"));
    }

    private static DeliveryWorker CreateWorker(string db, string channel, IDeliveryHandler handler) =>
        new(channel, handler, db, NullLogger<DeliveryWorker>.Instance);

    private static async Task MakeWebhookDueNowAsync(string db)
    {
        await using var connection = new SqlConnection(db);
        await connection.ExecuteAsync(
            "UPDATE dbo.crmActivityDelivery SET NextAttemptAt = DATEADD(SECOND, -1, SYSUTCDATETIME()) WHERE Channel = 'Webhook'");
    }

    private sealed class FailingHandler : IDeliveryHandler
    {
        public Task HandleAsync(DeliveryJob job, CancellationToken ct) => throw new HttpRequestException("Receiver is down");
    }
}
