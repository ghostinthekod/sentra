namespace Sentra.Response.Application;

/// <summary>
/// A command this module sends to itself when a response action becomes approved, and again after a pause
/// when the executor could not carry the action out: have the executor carry out the action.
/// </summary>
public sealed record ExecuteResponseAction(string TenantId, Guid ActionId);
