using Crm.Api.Activities;

namespace Crm.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class ActivityRegistrationTests(SqlServerFixture sql)
{
    [Fact]
    public async Task Concurrent_requests_with_the_same_RequestKey_create_exactly_one_activity()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);
        var service = new ActivityService(db);
        var request = new RegisterActivityRequest(contactId, "Call with customer", RequestKey: "key-123");

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => service.RegisterAsync(1, request)));

        Assert.Single(results, r => r.Status == RegisterStatus.Created);
        Assert.All(results, r => Assert.Contains(r.Status, new[] { RegisterStatus.Created, RegisterStatus.AlreadyExists }));
        Assert.Single(results.Select(r => r.ActivityId).Distinct());

        Assert.Equal(1, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.crmActivity"));
        Assert.Equal(2, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.crmActivityDelivery WHERE Status = 'Pending'"));
        Assert.Equal(1, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.cntContact WHERE LastActivityAt IS NOT NULL"));
    }

    [Fact]
    public async Task Same_RequestKey_in_another_tenant_is_a_different_activity()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var service = new ActivityService(db);
        var contactA = await TestData.CreateContactAsync(db, tenantId: 1);
        var contactB = await TestData.CreateContactAsync(db, tenantId: 2);

        var a = await service.RegisterAsync(1, new RegisterActivityRequest(contactA, "Meeting", "same-key"));
        var b = await service.RegisterAsync(2, new RegisterActivityRequest(contactB, "Meeting", "same-key"));

        Assert.Equal(RegisterStatus.Created, a.Status);
        Assert.Equal(RegisterStatus.Created, b.Status);
    }

    [Fact]
    public async Task Reusing_a_RequestKey_with_different_data_is_rejected()
    {
        var db = await sql.CreateMigratedDatabaseAsync();
        var service = new ActivityService(db);
        var contactId = await TestData.CreateContactAsync(db, tenantId: 1);

        await service.RegisterAsync(1, new RegisterActivityRequest(contactId, "Meeting", "key-1"));
        var second = await service.RegisterAsync(1, new RegisterActivityRequest(contactId, "Another title", "key-1"));

        Assert.Equal(RegisterStatus.KeyReusedWithDifferentData, second.Status);
        Assert.Equal(1, await TestData.CountAsync(db, "SELECT COUNT(*) FROM dbo.crmActivity"));
    }
}
