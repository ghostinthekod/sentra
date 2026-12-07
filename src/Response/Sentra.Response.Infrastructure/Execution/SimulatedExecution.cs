using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>What the simulated executor was asked to do, once per response action.</summary>
internal sealed record SimulatedExecution(
    Guid ActionId, TenantId TenantId, ResponseActionKind Kind, EntityKind TargetKind, string TargetId, DateTimeOffset ExecutedAt);
