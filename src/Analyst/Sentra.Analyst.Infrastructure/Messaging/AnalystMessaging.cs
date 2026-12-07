using Confluent.Kafka;
using JasperFx.CodeGeneration.Model;
using JasperFx.Resources;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sentra.Analyst.Application;
using Sentra.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Kafka;
using Wolverine.Postgresql;

namespace Sentra.Analyst.Infrastructure.Messaging;

public static class AnalystMessaging
{
    /// <summary>ADR 0001: every replica of the Analyst API joins this group, so each message about an incident is handled by one of them.</summary>
    public const string ConsumerGroup = "sentra-analyst";

    // Each host keeps Wolverine's inbox and outbox in a schema of its own, so no host picks up another's messages.
    private const string MessageStoreSchema = "wolverine_analyst";

    // ADR 0001: 12 partitions per topic, here in case this host is the first to create the topic.
    private const int TopicPartitions = 12;

    private static readonly TimeSpan[] RetryPauses = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2)];

    public static void ConfigureAnalystMessaging(this WolverineOptions options, string database, string kafka)
    {
        options.Discovery.IncludeAssembly(typeof(IncidentEscalatedHandler).Assembly);

        // The ports are implemented by internal classes, which generated handler code cannot construct itself,
        // so Wolverine resolves them from the container.
        options.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;
        options.PersistMessagesWithPostgresql(database, MessageStoreSchema);
        options.UseEntityFrameworkCoreTransactions();

        options.UseKafka(kafka)
            .ConfigureConsumers(consumer =>
            {
                consumer.GroupId = ConsumerGroup;

                // A new group starts at the oldest message: no escalation announced before the API first ran is skipped.
                consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
            })
            .AutoProvision();

        // ADR 0002: order per key needs a sequential listener; the durable inbox skips a redelivered message.
        options.ListenToKafkaTopic(Topics.Incidents).UseDurableInbox().Sequential();

        // Held response actions arrive here. The other messages on the topic have no handler in this host and are passed over.
        options.ListenToKafkaTopic(Topics.Responses).UseDurableInbox().Sequential();

        // ADR 0001 keeps what happens to an incident on one topic. This host reads its own message there and passes it over.
        options.PublishMessage<EscalationClosed>().ToKafkaTopic(Topics.Incidents)
            .Specification(topic => topic.NumPartitions = TopicPartitions)
            .UseDurableOutbox();

        // An analyst's decision goes where the held action came from. This host reads it back there and passes it over.
        options.PublishMessage<ApprovalDecided>().ToKafkaTopic(Topics.Responses)
            .Specification(topic => topic.NumPartitions = TopicPartitions)
            .UseDurableOutbox();

        // Two replicas can handle announcements of one incident, or of one held action, at the same moment.
        // The store refuses the second row; handled again, that announcement finds the first one and is done.
        options.Policies.OnException<DbUpdateException>(RefusedAsASecondRow).RetryTimes(1);

        // A message that breaks the contract fails the same way every time: set it aside at once
        // instead of holding up the messages behind it.
        options.Policies.OnException<ArgumentException>().MoveToErrorQueue();

        // Anything else may pass: the store or the broker was away for a moment. After these attempts the message
        // is set aside as a dead letter, so the ones behind it are handled (ADR 0001).
        options.Policies.OnAnyException().RetryWithCooldown(RetryPauses);

        options.Services.AddResourceSetupOnStartup();
    }

    private static bool RefusedAsASecondRow(DbUpdateException refused) =>
        refused.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
