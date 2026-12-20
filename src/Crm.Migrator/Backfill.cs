using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Migrator;

public sealed class Backfill(string connectionString, Action<string>? log = null)
{
    private const string CheckpointName = "crmActivityDelivery";

    public int BatchSize { get; init; } = 2000;
    public TimeSpan PauseBetweenBatches { get; init; } = TimeSpan.FromMilliseconds(100);

    public async Task RunAsync(CancellationToken ct = default)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        var lastId = await connection.ExecuteScalarAsync<long?>(
            "SELECT LastId FROM dbo.migBackfillCheckpoint WHERE Name = @Name", new { Name = CheckpointName }) ?? 0;

        var maxId = await connection.ExecuteScalarAsync<long?>("SELECT MAX(Id) FROM dbo.crmActivity") ?? 0;
        log?.Invoke($"Backfill from Id {lastId} to {maxId}");

        while (lastId < maxId && !ct.IsCancellationRequested)
        {
            var toId = Math.Min(lastId + BatchSize, maxId);

            await using var transaction = connection.BeginTransaction();
            await connection.ExecuteAsync(
                """
                INSERT INTO dbo.crmActivityDelivery (ActivityId, Channel, TenantId, Status, CompletedAt)
                SELECT a.Id, 'Notification', a.TenantId,
                       CASE WHEN a.NotificationCreated = 1 THEN 'Succeeded' ELSE 'LegacySkipped' END,
                       CASE WHEN a.NotificationCreated = 1 THEN a.CreatedAt END
                FROM dbo.crmActivity a
                WHERE a.Id > @FromId AND a.Id <= @ToId
                  AND NOT EXISTS (SELECT 1 FROM dbo.crmActivityDelivery d
                                  WHERE d.ActivityId = a.Id AND d.Channel = 'Notification');

                INSERT INTO dbo.crmActivityDelivery (ActivityId, Channel, TenantId, Status, CompletedAt)
                SELECT a.Id, 'Webhook', a.TenantId,
                       CASE WHEN a.WebhookSent = 1 THEN 'Succeeded' ELSE 'LegacySkipped' END,
                       CASE WHEN a.WebhookSent = 1 THEN a.CreatedAt END
                FROM dbo.crmActivity a
                WHERE a.Id > @FromId AND a.Id <= @ToId
                  AND NOT EXISTS (SELECT 1 FROM dbo.crmActivityDelivery d
                                  WHERE d.ActivityId = a.Id AND d.Channel = 'Webhook');

                UPDATE dbo.migBackfillCheckpoint SET LastId = @ToId, UpdatedAt = SYSUTCDATETIME() WHERE Name = @Name;
                IF @@ROWCOUNT = 0
                    INSERT INTO dbo.migBackfillCheckpoint (Name, LastId, UpdatedAt) VALUES (@Name, @ToId, SYSUTCDATETIME());
                """,
                new { FromId = lastId, ToId = toId, Name = CheckpointName },
                transaction, commandTimeout: 120);
            await transaction.CommitAsync(ct);

            log?.Invoke($"  Ids {lastId + 1}..{toId} done");
            lastId = toId;

            await Task.Delay(PauseBetweenBatches, ct);
        }
    }

    public async Task ResetCheckpointAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.ExecuteAsync("DELETE FROM dbo.migBackfillCheckpoint WHERE Name = @Name", new { Name = CheckpointName });
    }
}
