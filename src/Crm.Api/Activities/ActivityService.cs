using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Api.Activities;

public sealed record RegisterActivityRequest(long ContactId, string Title, string RequestKey);

public enum RegisterStatus { Created, AlreadyExists, ContactNotFound, KeyReusedWithDifferentData }

public sealed record RegisterResult(RegisterStatus Status, long? ActivityId = null, DateTime? CreatedAt = null);

public sealed class ActivityService(string connectionString)
{
    public async Task<RegisterResult> RegisterAsync(int tenantId, RegisterActivityRequest request)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var contactExists = await connection.ExecuteScalarAsync<bool>(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.cntContact WHERE Id = @ContactId AND TenantId = @TenantId) THEN 1 ELSE 0 END",
            new { request.ContactId, TenantId = tenantId });
        if (!contactExists)
            return new RegisterResult(RegisterStatus.ContactNotFound);

        var createdAt = DateTime.UtcNow;
        await using var transaction = connection.BeginTransaction();
        try
        {
            var activityId = await connection.ExecuteScalarAsync<long>(
                """
                INSERT INTO dbo.crmActivity (TenantId, ContactId, Title, CreatedAt, RequestKey)
                OUTPUT INSERTED.Id
                VALUES (@TenantId, @ContactId, @Title, @CreatedAt, @RequestKey);
                """,
                new { TenantId = tenantId, request.ContactId, request.Title, CreatedAt = createdAt, request.RequestKey },
                transaction);

            await connection.ExecuteAsync(
                """
                UPDATE dbo.cntContact
                SET LastActivityAt = @CreatedAt
                WHERE Id = @ContactId AND TenantId = @TenantId
                  AND (LastActivityAt IS NULL OR LastActivityAt < @CreatedAt);
                """,
                new { request.ContactId, TenantId = tenantId, CreatedAt = createdAt },
                transaction);

            await connection.ExecuteAsync(
                """
                INSERT INTO dbo.crmActivityDelivery (ActivityId, Channel, TenantId, Status)
                VALUES (@ActivityId, 'Notification', @TenantId, 'Pending'),
                       (@ActivityId, 'Webhook',      @TenantId, 'Pending');
                """,
                new { ActivityId = activityId, TenantId = tenantId },
                transaction);

            await transaction.CommitAsync();
            return new RegisterResult(RegisterStatus.Created, activityId, createdAt);
        }
        catch (SqlException ex) when (IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync();
            return await FindExistingAsync(connection, tenantId, request);
        }
    }

    private static bool IsUniqueViolation(SqlException ex) => ex.Number is 2601 or 2627;

    private static async Task<RegisterResult> FindExistingAsync(SqlConnection connection, int tenantId, RegisterActivityRequest request)
    {
        var existing = await connection.QuerySingleAsync<(long Id, long ContactId, string Title, DateTime CreatedAt)>(
            "SELECT Id, ContactId, Title, CreatedAt FROM dbo.crmActivity WHERE TenantId = @TenantId AND RequestKey = @RequestKey",
            new { TenantId = tenantId, request.RequestKey });

        if (existing.ContactId != request.ContactId || existing.Title != request.Title)
            return new RegisterResult(RegisterStatus.KeyReusedWithDifferentData, existing.Id);

        return new RegisterResult(RegisterStatus.AlreadyExists, existing.Id, existing.CreatedAt);
    }
}
