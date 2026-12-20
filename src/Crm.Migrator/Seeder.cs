using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Migrator;

public static class Seeder
{
    public static async Task SeedLegacyDataAsync(string connectionString, int activityCount, int tenantId = 1)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO dbo.cntContact (TenantId, LastActivityAt)
            SELECT TOP (100) @TenantId, NULL FROM sys.all_objects;

            DECLARE @FirstContact BIGINT = (SELECT MIN(Id) FROM dbo.cntContact WHERE TenantId = @TenantId);

            WITH numbers AS (
                SELECT TOP (@Count) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
                FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c
            )
            INSERT INTO dbo.crmActivity (TenantId, ContactId, Title, CreatedAt, WebhookSent, NotificationCreated)
            SELECT @TenantId,
                   @FirstContact + (n % 100),
                   CONCAT(N'Legacy activity ', n),
                   DATEADD(SECOND, -n, SYSUTCDATETIME()),
                   CASE WHEN n % 10 = 0 THEN 0 ELSE 1 END,
                   CASE WHEN n % 20 = 0 THEN 0 ELSE 1 END
            FROM numbers;
            """,
            new { TenantId = tenantId, Count = activityCount }, commandTimeout: 0);
    }
}
