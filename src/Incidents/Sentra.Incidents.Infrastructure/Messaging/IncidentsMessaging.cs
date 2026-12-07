using System.Globalization;
using Confluent.Kafka;
using JasperFx.CodeGeneration.Model;
using JasperFx.Resources;
using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.EntityFrameworkCore;
using Wolverine.Kafka;
using Wolverine.Postgresql;

namespace Sentra.Incidents.Infrastructure.Messaging;

public static class IncidentsMessaging
{
    /// <summary>ADR 0001: every replica of the Pipeline Worker joins this group, so they share the partitions.</summary>
    public const string ConsumerGroup = "sentra-pipeline";

    // Each host keeps Wolverine's inbox and outbox in a schema of its own, so no host picks up another's messages.
    private const string MessageStoreSchema = "wolverine_incidents";

    private const int TopicPartitions = 12;

    // Wolverine cancels a handler after a minute unless told otherwise. A triage waits for the agent
    // as long as the agent timeout allows, and must then still record the verdict.
    private static readonly TimeSpan HandlingTimeout =
        TimeSpan.Parse(IncidentTriageOptions.MaxAgentTimeout, CultureInfo.InvariantCulture) + TimeSpan.FromMinutes(1);

    public static void ConfigureIncidentsMessaging(this WolverineOptions options, string database, string kafka)
    {
        options.Discovery.IncludeAssembly(typeof(AlertReceivedHandler).Assembly);

        // The ports are implemented by internal classes, which generated handler code cannot construct itself,
        // so Wolverine resolves them from the container.
        options.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;
        options.PersistMessagesWithPostgresql(database, MessageStoreSchema);
        options.UseEntityFrameworkCoreTransactions();

        options.UseKafka(kafka)
            .ConfigureConsumers(consumer =>
            {
                consumer.GroupId = ConsumerGroup;

                // A new group starts at the oldest alert: nothing received before the worker first ran is skipped.
                consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
            })
            .AutoProvision();

        // ADR 0002: order per key needs a sequential listener; the durable inbox skips a redelivered message.
        options.ListenToKafkaTopic(Topics.Alerts).UseDurableInbox().Sequential();
        options.PublishToIncidentsTopic<IncidentOpened>();
        options.PublishToIncidentsTopic<AlertJoinedIncident>();
        options.PublishToIncidentsTopic<IncidentTriaged>();
        options.PublishToIncidentsTopic<IncidentAutoResolved>();
        options.PublishToIncidentsTopic<IncidentEscalated>();
        options.PublishMessage<RequestResponseAction>().ToKafkaTopic(Topics.Responses)
            .Specification(topic => topic.NumPartitions = TopicPartitions)
            .UseDurableOutbox();

        // An alert and a due triage can change one incident at the same moment. The loser of that race
        // is handled again and sees the winner's change.
        options.Policies.OnException<DbUpdateConcurrencyException>().RetryTimes(3);

        // ADR 0005: a scheduled message, here TriageIncident, survives a restart only when local queues are durable.
        options.Policies.UseDurableLocalQueues();

        options.DefaultExecutionTimeout = HandlingTimeout;

        options.Services.AddResourceSetupOnStartup();
    }

    private static void PublishToIncidentsTopic<TMessage>(this WolverineOptions options) =>
        options.PublishMessage<TMessage>().ToKafkaTopic(Topics.Incidents)
            .Specification(topic => topic.NumPartitions = TopicPartitions)
            .UseDurableOutbox();
}
