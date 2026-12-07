using JasperFx.Resources;
using Sentra.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Kafka;
using Wolverine.Postgresql;

namespace Sentra.Ingestion.Messaging;

internal static class IngestionMessaging
{
    // ADR 0001: enough partitions for the worker replicas to share.
    private const int AlertsTopicPartitions = 12;

    // Each host keeps Wolverine's inbox and outbox in a schema of its own, so no host picks up another's messages.
    private const string MessageStoreSchema = "wolverine_ingestion";

    public static void ConfigureIngestionMessaging(this WolverineOptions options, string database, string kafka)
    {
        options.PersistMessagesWithPostgresql(database, MessageStoreSchema);
        options.UseEntityFrameworkCoreTransactions();

        options.UseKafka(kafka).AutoProvision();
        options.PublishMessage<AlertReceived>().ToKafkaTopic(Topics.Alerts)
            .Specification(topic => topic.NumPartitions = AlertsTopicPartitions)
            .UseDurableOutbox();

        options.Services.AddResourceSetupOnStartup();
    }
}
