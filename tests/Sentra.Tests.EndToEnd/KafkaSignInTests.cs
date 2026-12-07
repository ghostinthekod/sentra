using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Incidents.Host;
using Wolverine;
using Wolverine.Kafka.Internals;

namespace Sentra.Tests.EndToEnd;

/// <summary>
/// Ticket 30, ADR 0027: configuration alone points a host at Event Hubs' Kafka endpoint, signed in as its managed identity.
/// The host is built, not started: nothing reaches a broker.
/// </summary>
public sealed class KafkaSignInTests
{
    [Fact]
    public async Task A_worker_configured_for_event_hubs_asks_for_an_entra_token_over_tls()
    {
        await using var worker = PipelineWorker.Build(
        [
            "--ConnectionStrings:sentra=Host=nowhere;Database=sentra",
            "--ConnectionStrings:kafka=sentra-test.servicebus.windows.net:9093",
            "--Kafka:SignIn=EntraId",
            "--Authentication:Enabled=false",
            "--Incidents:Triage:Engine=Rules",
            "--Incidents:Triage:Model:Provider=Ollama",
            "--Incidents:Triage:Claude:ApiKey=",
        ]);

        var kafka = worker.Services.GetRequiredService<WolverineOptions>().Transports.GetOrCreate<KafkaTransport>();

        Assert.Equal("sentra-test.servicebus.windows.net:9093", kafka.ConsumerConfig.BootstrapServers);
        Assert.Equal(SecurityProtocol.SaslSsl, kafka.ConsumerConfig.SecurityProtocol);
        Assert.Equal(SaslMechanism.OAuthBearer, kafka.ProducerConfig.SaslMechanism);
    }
}
