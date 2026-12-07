using Confluent.Kafka;
using JasperFx.CodeGeneration.Model;
using JasperFx.Resources;
using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using Sentra.Response.Application;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Kafka;
using Wolverine.Postgresql;

namespace Sentra.Response.Infrastructure.Messaging;

public static class ResponseMessaging
{
    /// <summary>ADR 0001: every replica of the Response Worker joins this group, so each request is handled by one of them.</summary>
    public const string ConsumerGroup = "sentra-response";

    // Each host keeps Wolverine's inbox and outbox in a schema of its own, so no host picks up another's messages.
    private const string MessageStoreSchema = "wolverine_response";

    // ADR 0001: 12 partitions per topic, here in case this host is the first to create the topic.
    private const int TopicPartitions = 12;

    private static readonly TimeSpan[] RetryPauses = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2)];

    public static void ConfigureResponseMessaging(this WolverineOptions options, string database, string kafka)
    {
        options.Discovery.IncludeAssembly(typeof(RequestResponseActionHandler).Assembly);

        // The ports are implemented by internal classes, which generated handler code cannot construct itself,
        // so Wolverine resolves them from the container.
        options.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;
        options.PersistMessagesWithPostgresql(database, MessageStoreSchema);
        options.UseEntityFrameworkCoreTransactions();

        options.UseKafka(kafka)
            .ConfigureConsumers(consumer =>
            {
                consumer.GroupId = ConsumerGroup;

                // A new group starts at the oldest message: no request made before the worker first ran is skipped.
                consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
            })
            .AutoProvision();

        // ADR 0002: order per key needs a sequential listener; the durable inbox skips a redelivered message.
        // The worker reads its own announcements here too and passes them over. An analyst's decision on a held
        // action arrives here as well, from the Analyst API.
        options.ListenToKafkaTopic(Topics.Responses).UseDurableInbox().Sequential();
        options.PublishToResponsesTopic<ResponseActionApproved>();
        options.PublishToResponsesTopic<ResponseActionBlocked>();
        options.PublishToResponsesTopic<ResponseActionHeld>();
        options.PublishToResponsesTopic<ResponseActionExpired>();
        options.PublishToResponsesTopic<ResponseActionExecuted>();
        options.PublishToResponsesTopic<ResponseActionFailed>();

        // ADR 0015: the worker's commands to itself, ExpireResponseAction and ExecuteResponseAction, survive a restart
        // only when local queues are durable.
        options.Policies.UseDurableLocalQueues();

        // A message that breaks the contract fails the same way every time: set it aside at once.
        options.Policies.OnException<ArgumentException>().MoveToErrorQueue();

        // A decision and a timeout can change one held action at the same moment, and so can two deliveries of
        // the command that executes one. The loser of that race is handled again and sees the winner's change.
        options.Policies.OnException<DbUpdateConcurrencyException>().RetryTimes(3);

        // Anything else may pass: the store away for a moment, or a second action for one incident, which the store
        // refuses when two replicas handle its requests at once; tried again, that request finds the first action.
        // After these attempts the message is set aside as a dead letter,
        // so the ones behind it are handled (ADR 0001).
        options.Policies.OnAnyException().RetryWithCooldown(RetryPauses);

        options.Services.AddResourceSetupOnStartup();
    }

    private static void PublishToResponsesTopic<TMessage>(this WolverineOptions options) =>
        options.PublishMessage<TMessage>().ToKafkaTopic(Topics.Responses)
            .Specification(topic => topic.NumPartitions = TopicPartitions)
            .UseDurableOutbox();
}
