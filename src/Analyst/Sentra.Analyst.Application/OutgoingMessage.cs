namespace Sentra.Analyst.Application;

/// <summary>A message this module sends to other modules, with the key that keeps messages about one entity in order.</summary>
public sealed record OutgoingMessage(object Message, string PartitionKey);
