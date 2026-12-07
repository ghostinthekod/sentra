namespace Sentra.Analyst.Domain;

/// <summary>What a held response action would do to the tenant's environment.</summary>
public enum ResponseActionKind
{
    IsolateDevice,
    DisableUser,
}
