using Azure.Core;
using Azure.Identity;
using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Wolverine;
using Wolverine.Kafka;

namespace Sentra.KafkaSignIn;

/// <summary>
/// How a host signs in to its Kafka broker, chosen by configuration and added after the module's own Kafka setup, so the
/// module's code is the same against the local Kafka container and against Event Hubs (ADR 0027).
/// </summary>
public static class KafkaSignIn
{
    public const string SettingKey = "Kafka:SignIn";

    /// <summary>The setting's value for signing in as the host's managed identity, as the AppHost sets it in Azure.</summary>
    public const string EntraId = "EntraId";

    private const string None = "None";

    public static WolverineOptions SignInToKafka(this WolverineOptions options, IConfiguration configuration, string bootstrapServers)
    {
        switch (configuration[SettingKey] ?? None)
        {
            case None:
                return options;
            case EntraId:
                return options.SignInToKafka(bootstrapServers, Credential(configuration));
            case var unknown:
                throw new InvalidOperationException($"{SettingKey} is {None} or {EntraId}, not '{unknown}'.");
        }
    }

    /// <summary>Signs every Kafka client in with tokens from this credential: the managed identity in Azure, a fake in tests.</summary>
    internal static WolverineOptions SignInToKafka(this WolverineOptions options, string bootstrapServers, TokenCredential credential)
    {
        var token = new EventHubsTokenSource(credential, bootstrapServers);
        options.ConfigureKafka(bootstrapServers)
            .ConfigureClient(SaslOverTls)
            .AutoProvision(SaslOverTls)
            .ConfigureProducerBuilders(producer => producer.SetOAuthBearerTokenRefreshHandler(token.Refresh))
            .ConfigureConsumerBuilders(consumer => consumer.SetOAuthBearerTokenRefreshHandler(token.Refresh))
            .ConfigureAdminClientBuilders(admin => admin.SetOAuthBearerTokenRefreshHandler(token.Refresh));
        return options;
    }

    private static void SaslOverTls(ClientConfig client)
    {
        client.SecurityProtocol = SecurityProtocol.SaslSsl;
        client.SaslMechanism = SaslMechanism.OAuthBearer;
    }

    // Container Apps names the identity it gives the app in AZURE_CLIENT_ID; without it, the system-assigned identity.
    private static ManagedIdentityCredential Credential(IConfiguration configuration) =>
        configuration["AZURE_CLIENT_ID"] is { Length: > 0 } clientId
            ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
            : new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned);
}
