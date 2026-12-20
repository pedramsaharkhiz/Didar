using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Worker;

public sealed class DeliveryWorker(string channel, IDeliveryHandler handler, string connectionString, ILogger<DeliveryWorker> logger)
    : BackgroundService
{
    public const int MaxAttempts = 5;
    private const int BatchSize = 20;
    private const int LeaseSeconds = 300;
    private const int RetryDelaySeconds = 30;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = 0;
            try
            {
                processed = await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "{Channel} worker failed, retrying in {Interval}", channel, PollInterval);
            }

            if (processed == 0)
                await Task.Delay(PollInterval, stoppingToken);
        }
    }

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var activityIds = await ClaimBatchAsync(ct);

        foreach (var activityId in activityIds)
        {
            try
            {
                await handler.HandleAsync(activityId, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "{Channel} delivery for activity {ActivityId} failed", channel, activityId);
                await RecordFailureAsync(activityId, ex);
            }
        }

        return activityIds.Count;
    }

    public async Task<IReadOnlyList<long>> ClaimBatchAsync(CancellationToken ct = default)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        var activityIds = await connection.QueryAsync<long>(
            """
            WITH next AS
            (
                SELECT TOP (@BatchSize) ActivityId, NextAttemptAt
                FROM dbo.crmActivityDelivery WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE Channel = @Channel AND Status = 'Pending' AND NextAttemptAt <= SYSUTCDATETIME()
                ORDER BY NextAttemptAt
            )
            UPDATE next
            SET NextAttemptAt = DATEADD(SECOND, @LeaseSeconds, SYSUTCDATETIME())
            OUTPUT inserted.ActivityId;
            """,
            new { BatchSize, Channel = channel, LeaseSeconds });

        return activityIds.ToList();
    }

    private async Task RecordFailureAsync(long activityId, Exception ex)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.ExecuteAsync(
            """
            UPDATE dbo.crmActivityDelivery
            SET Attempts = Attempts + 1,
                LastError = LEFT(@Error, 1000),
                Status = CASE WHEN Attempts + 1 >= @MaxAttempts THEN 'Failed' ELSE Status END,
                NextAttemptAt = DATEADD(SECOND, @RetryDelaySeconds, SYSUTCDATETIME())
            WHERE ActivityId = @ActivityId AND Channel = @Channel AND Status = 'Pending';
            """,
            new { ActivityId = activityId, Channel = channel, Error = ex.Message, MaxAttempts, RetryDelaySeconds });
    }
}
