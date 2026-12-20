using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Worker;

public sealed class NotificationHandler(string connectionString) : IDeliveryHandler
{
    public async Task HandleAsync(long activityId, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = connection.BeginTransaction();
        try
        {
            await connection.ExecuteAsync(
                """
                UPDATE dbo.crmActivity SET NotificationCreated = 1 WHERE Id = @ActivityId;

                INSERT INTO dbo.crmNotification (TenantId, ActivityId, ContactId, Message)
                SELECT TenantId, Id, ContactId, CONCAT(N'New activity: ', Title)
                FROM dbo.crmActivity
                WHERE Id = @ActivityId;

                UPDATE dbo.crmActivityDelivery
                SET Status = 'Succeeded', Attempts = Attempts + 1, CompletedAt = SYSUTCDATETIME(), LastError = NULL
                WHERE ActivityId = @ActivityId AND Channel = 'Notification';
                """,
                new { ActivityId = activityId },
                transaction);

            await transaction.CommitAsync(ct);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await transaction.RollbackAsync(ct);
        }
    }
}
