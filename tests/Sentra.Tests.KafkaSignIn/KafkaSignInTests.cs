using Azure.Core;
using Azure.Identity;
using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Sentra.KafkaSignIn;
using Wolverine;
using Wolverine.Kafka;
using Wolverine.Kafka.Internals;

namespace Sentra.Tests.KafkaSignIn;

/// <summary>Ticket 30, ADR 0027: a host signs in to Event Hubs' Kafka endpoint as its managed identity when configured to.</summary>
public sealed class KafkaSignInTests
{
    private const string EventHubs = "sentra-test.servicebus.windows.net:9093";

    [Fact]
    public void Without_configuration_a_host_talks_to_kafka_as_its_module_set_it_up()
    {
        var transport = KafkaOf(Settings());

        Assert.Null(transport.ProducerConfig.SecurityProtocol);
        Assert.Null(transport.ConsumerConfig.SecurityProtocol);
    }

    [Fact]
    public void Signed_in_through_entra_id_a_host_asks_for_an_oauth_token_over_tls()
    {
        var transport = KafkaOf(Settings(("Kafka:SignIn", "EntraId")));

        Assert.Equal(SecurityProtocol.SaslSsl, transport.ProducerConfig.SecurityProtocol);
        Assert.Equal(SaslMechanism.OAuthBearer, transport.ProducerConfig.SaslMechanism);
        Assert.Equal(SecurityProtocol.SaslSsl, transport.ConsumerConfig.SecurityProtocol);
        Assert.Equal(SaslMechanism.OAuthBearer, transport.ConsumerConfig.SaslMechanism);
        Assert.Equal(SecurityProtocol.SaslSsl, transport.AdminClientConfig.SecurityProtocol);
        Assert.Equal(SaslMechanism.OAuthBearer, transport.AdminClientConfig.SaslMechanism);
    }

    [Fact]
    public void An_unknown_way_of_signing_in_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => KafkaOf(Settings(("Kafka:SignIn", "Password"))));
    }

    [Fact]
    public void The_token_is_asked_for_the_event_hubs_namespace_and_carries_its_expiry()
    {
        var credential = new FixedCredential("token-1", DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000));

        var answer = new EventHubsTokenSource(credential, EventHubs).Next();

        Assert.Equal(["https://sentra-test.servicebus.windows.net/.default"], credential.AskedScopes);
        var token = Assert.IsType<KafkaToken>(answer);
        Assert.Equal("token-1", token.Value);
        Assert.Equal(1_800_000_000_000, token.ExpiresAtUnixMilliseconds);
    }

    [Fact]
    public void A_credential_that_cannot_sign_in_is_answered_with_its_reason_for_the_client()
    {
        var answer = new EventHubsTokenSource(new RefusingCredential(), EventHubs).Next();

        var failure = Assert.IsType<KafkaTokenFailure>(answer);
        Assert.Contains("no managed identity here", failure.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_client_the_host_creates_asks_the_managed_identity_for_its_token()
    {
        var credential = new FixedCredential("token-1", DateTimeOffset.UtcNow.AddHours(1));
        var options = new WolverineOptions();
        options.UseKafka(EventHubs);
        options.SignInToKafka(EventHubs, credential);
        var transport = options.Transports.GetOrCreate<KafkaTransport>();

        // Built as Wolverine builds its clients: its settings, then the builder hooks. librdkafka asks for a token as soon as
        // a client polls, before it reaches any broker.
        var producerBuilder = new ProducerBuilder<string, byte[]>(transport.ProducerConfig);
        transport.ConfigureProducerBuilders(producerBuilder);
        using (var producer = producerBuilder.Build())
        {
            producer.Poll(TimeSpan.FromSeconds(1));
        }

        var consumerBuilder = new ConsumerBuilder<string, byte[]>(new ConsumerConfig(transport.ConsumerConfig) { GroupId = "sign-in-test" });
        transport.ConfigureConsumerBuilders(consumerBuilder);
        using (var consumer = consumerBuilder.Build())
        {
            consumer.Consume(TimeSpan.FromSeconds(1));
        }

        var adminBuilder = new AdminClientBuilder(transport.AdminClientConfig);
        transport.ConfigureAdminClientBuilders(adminBuilder);
        using (adminBuilder.Build())
        {
            WaitUntil(() => credential.AskedScopes.Count == 3);
        }

        Assert.Equal(3, credential.AskedScopes.Count);
    }

    private static void WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(50);
        }
    }

    private static KafkaTransport KafkaOf(IConfiguration configuration)
    {
        var options = new WolverineOptions();
        options.UseKafka(EventHubs);
        options.SignInToKafka(configuration, EventHubs);
        return options.Transports.GetOrCreate<KafkaTransport>();
    }

    private static IConfiguration Settings(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Key, (string?)setting.Value))).Build();

    private sealed class FixedCredential(string token, DateTimeOffset expiresOn) : TokenCredential
    {
        private readonly Lock _asking = new();

        public List<string> AskedScopes { get; } = [];

        // Kafka clients ask on their own threads.
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            lock (_asking)
            {
                AskedScopes.AddRange(requestContext.Scopes);
            }

            return new AccessToken(token, expiresOn);
        }

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }

    private sealed class RefusingCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new AuthenticationFailedException("no managed identity here");

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }
}
