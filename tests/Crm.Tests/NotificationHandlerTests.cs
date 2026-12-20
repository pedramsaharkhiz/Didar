using Crm.Api.Activities;
using Crm.Worker;

namespace Crm.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class NotificationHandlerTests(SqlServerFixture sql)
{
    [Fact]
    public async Task Processing_the_same_delivery_several_times_creates_one_notification()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);
        var registered = await new ActivityService(db).RegisterAsync(1, new RegisterActivityRequest(contactId, "Call", "key-1"));
        var job = new DeliveryJob(registered.ActivityId!.Value, TenantId: 1, Attempts: 0);
        var handler = new NotificationHandler(db);

        await handler.HandleAsync(job, CancellationToken.None);
        await handler.HandleAsync(job, CancellationToken.None);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => handler.HandleAsync(job, CancellationToken.None)));

        Assert.Equal(1, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.crmNotification"));
        Assert.Equal(1, await TestData.CountAsync(db,
            "SELECT COUNT(*) FROM dbo.crmActivityDelivery WHERE Channel = 'Notification' AND Status = 'Succeeded'"));
        Assert.Equal(1, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.crmActivity WHERE NotificationCreated = 1"));
    }
}
