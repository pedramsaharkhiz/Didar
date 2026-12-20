using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Migrator;

public sealed record VerifyResult(long ActivitiesWithoutDeliveryRows, long OldAndNewStatusMismatches)
{
    public bool IsOk => ActivitiesWithoutDeliveryRows == 0 && OldAndNewStatusMismatches == 0;
}

public static class Verifier
{
    public static async Task<VerifyResult> RunAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var missing = await connection.ExecuteScalarAsync<long>(
            """
            SELECT COUNT_BIG(*)
            FROM dbo.crmActivity a
            WHERE NOT EXISTS (SELECT 1 FROM dbo.crmActivityDelivery d WHERE d.ActivityId = a.Id AND d.Channel = 'Notification')
               OR NOT EXISTS (SELECT 1 FROM dbo.crmActivityDelivery d WHERE d.ActivityId = a.Id AND d.Channel = 'Webhook');
            """, commandTimeout: 0);

        var mismatches = await connection.ExecuteScalarAsync<long>(
            """
            SELECT COUNT_BIG(*)
            FROM dbo.crmActivity a
            JOIN dbo.crmActivityDelivery d ON d.ActivityId = a.Id
            WHERE (d.Channel = 'Notification' AND (CASE WHEN d.Status = 'Succeeded' THEN 1 ELSE 0 END) <> a.NotificationCreated)
               OR (d.Channel = 'Webhook'      AND (CASE WHEN d.Status = 'Succeeded' THEN 1 ELSE 0 END) <> a.WebhookSent);
            """, commandTimeout: 0);

        return new VerifyResult(missing, mismatches);
    }
}
