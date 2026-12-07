using System.ComponentModel.DataAnnotations;
using Sentra.Projections.Messaging;

namespace Sentra.Projections;

/// <summary>Settings of the Projection Worker, from the <c>Projections</c> section.</summary>
public sealed record ProjectionsOptions
{
    public const string Section = "Projections";

    /// <summary>The Kafka consumer group the worker reads under. A rebuild names a new one (ADR 0022).</summary>
    [Required(AllowEmptyStrings = false)]
    [RegularExpression(@"^\S+$", ErrorMessage = "A consumer group has no white space.")]
    public string ConsumerGroup { get; init; } = ProjectionsMessaging.ConsumerGroup;
}
