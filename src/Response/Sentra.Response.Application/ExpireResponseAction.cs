namespace Sentra.Response.Application;

/// <summary>
/// A command this module sends to itself when it holds a response action, delivered once the tenant's approval
/// time limit has passed: expire the action, unless an analyst has decided on it by then.
/// </summary>
public sealed record ExpireResponseAction(string TenantId, Guid ActionId);
