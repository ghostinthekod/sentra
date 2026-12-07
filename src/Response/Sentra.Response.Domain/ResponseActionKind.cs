namespace Sentra.Response.Domain;

/// <summary>What a response action does to the tenant's environment.</summary>
public enum ResponseActionKind
{
    IsolateDevice,
    DisableUser,
}
