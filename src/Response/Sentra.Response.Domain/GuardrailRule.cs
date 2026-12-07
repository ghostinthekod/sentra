namespace Sentra.Response.Domain;

/// <summary>What a tenant's guardrail policy says about one kind of response action.</summary>
public enum GuardrailRule
{
    Approve,
    Block,
    HoldForApproval,
}
