using Azure.Core;
using Azure.Identity;
using Confluent.Kafka;

namespace Sentra.KafkaSignIn;

/// <summary>What a Kafka client is told when it asks for a token: one, or why there is none.</summary>
internal abstract record KafkaTokenAnswer;

/// <summary>An access token as a Kafka client hands it to the broker.</summary>
internal sealed record KafkaToken(string Value, long ExpiresAtUnixMilliseconds) : KafkaTokenAnswer;

/// <summary>No token: the client retries, and reports the reason as a broker error meanwhile.</summary>
internal sealed record KafkaTokenFailure(string Reason) : KafkaTokenAnswer;

/// <summary>
/// Gets Entra ID tokens for an Event Hubs namespace and hands them to a Kafka client when it asks for one (ADR 0027).
/// </summary>
internal sealed class EventHubsTokenSource(TokenCredential credential, string bootstrapServers)
{
    // The principal name is only logged by the client; Event Hubs reads who is signing in from the token itself.
    private const string Principal = "sentra-host";

    private readonly TokenRequestContext _forTheNamespace = new([$"https://{HostOf(bootstrapServers)}/.default"]);

    // The client asks on its own thread and waits for the answer, so the credential is asked synchronously.
    public KafkaTokenAnswer Next()
    {
        try
        {
            var token = credential.GetToken(_forTheNamespace, CancellationToken.None);
            return new KafkaToken(token.Token, token.ExpiresOn.ToUnixTimeMilliseconds());
        }
        catch (AuthenticationFailedException failure)
        {
            return new KafkaTokenFailure(failure.Message);
        }
    }

    /// <summary>The refresh handler a Kafka client calls whenever it needs a token.</summary>
    public void Refresh(IClient client, string configuration)
    {
        switch (Next())
        {
            case KafkaToken token:
                client.OAuthBearerSetToken(token.Value, token.ExpiresAtUnixMilliseconds, Principal);
                break;
            case KafkaTokenFailure failure:
                client.OAuthBearerSetTokenFailure(failure.Reason);
                break;
        }
    }

    private static string HostOf(string bootstrapServers) => bootstrapServers.Split(',')[0].Split(':')[0];
}
