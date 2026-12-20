namespace Crm.Worker;

public interface IDeliveryHandler
{
    Task HandleAsync(long activityId, CancellationToken ct);
}
