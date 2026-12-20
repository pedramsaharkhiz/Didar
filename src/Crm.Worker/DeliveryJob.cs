namespace Crm.Worker;

public sealed record DeliveryJob(long ActivityId, int TenantId, int Attempts);
