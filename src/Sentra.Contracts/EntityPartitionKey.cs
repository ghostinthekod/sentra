namespace Sentra.Contracts;

/// <summary>
/// The Kafka key shared by every topic: events about one entity in one tenant land on one partition, so they stay in order.
/// </summary>
public static class EntityPartitionKey
{
    public static string For(TenantId tenantId, string entityKind, string entityId) => $"{tenantId}:{entityKind}:{entityId}";
}
