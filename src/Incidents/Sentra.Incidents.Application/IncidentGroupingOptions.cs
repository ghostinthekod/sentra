using System.ComponentModel.DataAnnotations;

namespace Sentra.Incidents.Application;

public sealed class IncidentGroupingOptions
{
    public const string Section = "Incidents:Grouping";

    /// <summary>How long after its first alert an incident still takes alerts about the same entity.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(30);
}
