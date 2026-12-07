using Confluent.Kafka;
using JasperFx.CodeGeneration.Model;
using JasperFx.Resources;
using Sentra.Contracts;
using Sentra.Projections.Metrics;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.Kafka;
using Wolverine.Postgresql;

namespace Sentra.Projections.Messaging;

public static class ProjectionsMessaging
{
    /// <summary>ADR 0001: every replica of the Projection Worker joins this group. A rebuild uses a group of its own (ADR 0022).</summary>
    public const string ConsumerGroup = "sentra-projections";

    // Each host keeps Wolverine's inbox and outbox in a schema of its own, so no host picks up another's messages.
    private const string MessageStoreSchema = "wolverine_projections";

    private static readonly TimeSpan[] RetryPauses = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2)];

    public static void ConfigureProjectionsMessaging(this WolverineOptions options, string database, string kafka, string consumerGroup)
    {
        options.Discovery.IncludeAssembly(typeof(IncidentMetricsHandler).Assembly);

        // The DbContext is built by a factory registration, which generated handler code cannot construct itself,
        // so Wolverine resolves it from the container.
        options.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;
        options.PersistMessagesWithPostgresql(database, MessageStoreSchema);

        // No auto-provisioning: this host only reads, and the hosts that publish create the topics with their partitions.
        options.UseKafka(kafka)
            .ConfigureConsumers(consumer =>
            {
                consumer.GroupId = consumerGroup;

                // A new group starts at the oldest message: that is what makes a rebuild read everything.
                consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
            });

        // The durable inbox skips a quick redelivery; the rows are written so that any other second copy changes nothing.
        // The other messages on the topic have no handler in this host and are passed over.
        options.ListenToKafkaTopic(Topics.Incidents).UseDurableInbox().Sequential();

        // A message that breaks the contract fails the same way every time: set it aside at once.
        options.Policies.OnException<ArgumentException>().MoveToErrorQueue();

        // Anything else may pass: the store was away for a moment. After these attempts the message is set aside as a dead letter.
        options.Policies.OnAnyException().RetryWithCooldown(RetryPauses);

        options.Services.AddResourceSetupOnStartup();
    }
}
