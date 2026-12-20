namespace Crm.Worker;

public interface IDeliveryHandler
{
    Task HandleAsync(DeliveryJob job, CancellationToken ct);
}
