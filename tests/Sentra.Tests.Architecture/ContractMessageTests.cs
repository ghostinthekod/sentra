using System.Reflection;
using Sentra.Contracts;
using Wolverine.Attributes;

namespace Sentra.Tests.Architecture;

/// <summary>
/// The shape every message between modules has, from CLAUDE.md. Whether a message is well named,
/// as a fact in the past tense or as a command in the imperative, is a judgement and stays with the reviewer.
/// </summary>
public sealed class ContractMessageTests
{
    private const string IdentityPrefix = "sentra.";

    // What the contracts hold besides messages: static classes of names, the tenant id, and what a message is made of.
    private static readonly Type[] PartsOfMessages = [typeof(TenantId), typeof(Lookup)];

    private static readonly Type[] Messages =
    [
        .. typeof(Topics).Assembly.GetExportedTypes().Where(type => !IsStatic(type) && !PartsOfMessages.Contains(type)),
    ];

    public static TheoryData<Type> EveryMessage => [.. Messages];

    [Fact]
    public void The_contracts_hold_messages() => Assert.NotEmpty(Messages);

    [Theory]
    [MemberData(nameof(EveryMessage))]
    public void A_message_is_a_sealed_record(Type message)
    {
        // A record class is recognised by the clone method the compiler gives it.
        Assert.True(message.IsClass && message.GetMethod("<Clone>$") is not null, $"{message.Name} is not a record class.");
        Assert.True(message.IsSealed, $"{message.Name} is not sealed.");
    }

    [Theory]
    [MemberData(nameof(EveryMessage))]
    public void A_message_belongs_to_a_tenant(Type message) =>
        Assert.Equal(typeof(TenantId), message.GetProperty(nameof(TenantId))?.PropertyType);

    [Theory]
    [MemberData(nameof(EveryMessage))]
    public void A_message_has_an_identity_of_its_own_words(Type message)
    {
        var identity = IdentityOf(message);

        Assert.NotNull(identity);
        Assert.StartsWith(IdentityPrefix, identity, StringComparison.Ordinal);
        Assert.True(identity.Length > IdentityPrefix.Length, $"{message.Name} has only the prefix as its identity.");
    }

    /// <summary>
    /// The identities are what travels and what waits in topics and outboxes. Changing one orphans the messages
    /// already sent, so it is a deliberate edit of this list and never a side effect of renaming a class.
    /// </summary>
    [Fact]
    public void The_identities_that_travel_are_these()
    {
        string[] expected =
        [
            "sentra.alert-joined-incident",
            "sentra.alert-received",
            "sentra.approval-decided",
            "sentra.escalation-closed",
            "sentra.incident-auto-resolved",
            "sentra.incident-escalated",
            "sentra.incident-opened",
            "sentra.incident-triaged",
            "sentra.request-response-action",
            "sentra.response-action-approved",
            "sentra.response-action-blocked",
            "sentra.response-action-executed",
            "sentra.response-action-expired",
            "sentra.response-action-failed",
            "sentra.response-action-held",
        ];

        Assert.Equal(expected, Messages.Select(IdentityOf).Order(StringComparer.Ordinal));
    }

    private static string? IdentityOf(Type message) => message.GetCustomAttribute<MessageIdentityAttribute>()?.Alias;

    private static bool IsStatic(Type type) => type.IsAbstract && type.IsSealed;
}
