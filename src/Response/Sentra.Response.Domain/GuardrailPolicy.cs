namespace Sentra.Response.Domain;

/// <summary>One tenant's rules deciding whether a response action is approved, blocked or held for approval.</summary>
public sealed class GuardrailPolicy
{
    private readonly List<Entity> _protectedEntities = [];

    public GuardrailPolicy(TenantId tenantId, GuardrailRule isolateDevice, GuardrailRule disableUser, IEnumerable<Entity> protectedEntities)
        : this(tenantId, isolateDevice, disableUser, protectedEntities, DefaultApprovalTimeLimit)
    {
    }

    public GuardrailPolicy(
        TenantId tenantId, GuardrailRule isolateDevice, GuardrailRule disableUser, IEnumerable<Entity> protectedEntities,
        TimeSpan approvalTimeLimit)
        : this(tenantId, isolateDevice, disableUser, approvalTimeLimit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(approvalTimeLimit, TimeSpan.Zero);
        _protectedEntities.AddRange(protectedEntities);
    }

    // Used when a policy is loaded from the store, which fills in the protected entities afterwards.
    private GuardrailPolicy(TenantId tenantId, GuardrailRule isolateDevice, GuardrailRule disableUser, TimeSpan approvalTimeLimit)
    {
        TenantId = tenantId;
        IsolateDevice = isolateDevice;
        DisableUser = disableUser;
        ApprovalTimeLimit = approvalTimeLimit;
    }

    /// <summary>How long an analyst has when the tenant set no limit of its own.</summary>
    public static TimeSpan DefaultApprovalTimeLimit { get; } = TimeSpan.FromHours(1);

    public TenantId TenantId { get; }

    public GuardrailRule IsolateDevice { get; private set; }

    public GuardrailRule DisableUser { get; private set; }

    /// <summary>How long a held action waits for an analyst's decision before it expires.</summary>
    public TimeSpan ApprovalTimeLimit { get; private set; }

    /// <summary>The users and devices no response action may target, such as a domain controller.</summary>
    public IReadOnlyCollection<Entity> ProtectedEntities => _protectedEntities;

    /// <summary>The policy of a tenant that has set none: nothing changes its environment unasked.</summary>
    public static GuardrailPolicy HoldEverything(TenantId tenantId) =>
        new(tenantId, GuardrailRule.HoldForApproval, GuardrailRule.HoldForApproval, DefaultApprovalTimeLimit);

    public GuardrailDecision Decide(ResponseActionKind kind, Entity target)
    {
        if (_protectedEntities.Contains(target))
        {
            return new GuardrailDecision(
                GuardrailOutcome.Blocked,
                $"{target.Kind.ToString().ToLowerInvariant()} {target.Id} is protected by the tenant's guardrail policy.");
        }

        var rule = RuleFor(kind);
        var action = InWords(kind);
        return rule switch
        {
            GuardrailRule.Approve => new GuardrailDecision(GuardrailOutcome.Approved, $"The tenant's guardrail policy approves {action}."),
            GuardrailRule.Block => new GuardrailDecision(GuardrailOutcome.Blocked, $"The tenant's guardrail policy blocks {action}."),
            _ => new GuardrailDecision(
                GuardrailOutcome.HeldForApproval, $"The tenant's guardrail policy holds {action} for an analyst's approval."),
        };
    }

    private GuardrailRule RuleFor(ResponseActionKind kind) => kind switch
    {
        ResponseActionKind.IsolateDevice => IsolateDevice,
        ResponseActionKind.DisableUser => DisableUser,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The policy has no rule for this kind of action."),
    };

    private static string InWords(ResponseActionKind kind) => kind == ResponseActionKind.IsolateDevice ? "isolating a device" : "disabling a user";
}
