using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Worker;

public sealed class DeliveryWorker(string channel, IDeliveryHandler handler, string connectionString, ILogger<DeliveryWorker> logger)
    : BackgroundService
{
    public const int MaxAttempts = 5;
    private const int BatchSize = 20;
    private const int LeaseSeconds = 300;
    private const int MaxRetryDelaySeconds = 300;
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
        var jobs = await ClaimBatchAsync(ct);

        foreach (var job in jobs)
        {
            try
            {
                await handler.HandleAsync(job, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "{Channel} delivery for activity {ActivityId} failed", channel, job.ActivityId);
                await RecordFailureAsync(job, ex);
            }
        }

        return jobs.Count;
    }

    public async Task<IReadOnlyList<DeliveryJob>> ClaimBatchAsync(CancellationToken ct = default)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        var jobs = await connection.QueryAsync<DeliveryJob>(
            """
            WITH next AS
            (
                SELECT TOP (@BatchSize) ActivityId, TenantId, Attempts, NextAttemptAt
                FROM dbo.crmActivityDelivery WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE Channel = @Channel AND Status = 'Pending' AND NextAttemptAt <= SYSUTCDATETIME()
                ORDER BY NextAttemptAt
            )
            UPDATE next
            SET NextAttemptAt = DATEADD(SECOND, @LeaseSeconds, SYSUTCDATETIME())
            OUTPUT inserted.ActivityId, inserted.TenantId, inserted.Attempts;
            """,
            new { BatchSize, Channel = channel, LeaseSeconds });

        return jobs.ToList();
    }

    private async Task RecordFailureAsync(DeliveryJob job, Exception ex)
    {
        var delaySeconds = (int)Math.Min(Math.Pow(2, job.Attempts + 1), MaxRetryDelaySeconds);

        await using var connection = new SqlConnection(connectionString);
        await connection.ExecuteAsync(
            """
            UPDATE dbo.crmActivityDelivery
            SET Attempts = Attempts + 1,
                LastError = LEFT(@Error, 1000),
                Status = CASE WHEN Attempts + 1 >= @MaxAttempts THEN 'Failed' ELSE Status END,
                NextAttemptAt = DATEADD(SECOND, @DelaySeconds, SYSUTCDATETIME())
            WHERE ActivityId = @ActivityId AND Channel = @Channel AND Status = 'Pending';
            """,
            new { job.ActivityId, Channel = channel, Error = ex.Message, MaxAttempts, DelaySeconds = delaySeconds });
    }
}
