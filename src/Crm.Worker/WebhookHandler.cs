using System.Net.Http.Json;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Worker;

public sealed class WebhookHandler(string connectionString, HttpClient httpClient, string webhookUrl) : IDeliveryHandler
{
    public async Task HandleAsync(long activityId, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        var status = await connection.ExecuteScalarAsync<string?>(
            "SELECT Status FROM dbo.crmActivityDelivery WHERE ActivityId = @ActivityId AND Channel = 'Webhook'",
            new { ActivityId = activityId });
        if (status == "Succeeded")
            return;

        var activity = await connection.QuerySingleAsync<ActivityPayload>(
            "SELECT Id AS ActivityId, TenantId, ContactId, Title, CreatedAt FROM dbo.crmActivity WHERE Id = @ActivityId",
            new { ActivityId = activityId });

        using var request = new HttpRequestMessage(HttpMethod.Post, webhookUrl)
        {
            Content = JsonContent.Create(activity),
        };
        request.Headers.Add("Idempotency-Key", $"activity-{activityId}");

        using var response = await httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        await using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(
            """
            UPDATE dbo.crmActivity SET WebhookSent = 1 WHERE Id = @ActivityId;

            UPDATE dbo.crmActivityDelivery
            SET Status = 'Succeeded', Attempts = Attempts + 1, CompletedAt = SYSUTCDATETIME(), LastError = NULL
            WHERE ActivityId = @ActivityId AND Channel = 'Webhook';
            """,
            new { ActivityId = activityId }, transaction);
        await transaction.CommitAsync(ct);
    }

    private sealed record ActivityPayload(long ActivityId, int TenantId, long ContactId, string Title, DateTime CreatedAt);
}
