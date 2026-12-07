namespace Sentra.Contracts;

/// <summary>The Kafka topics modules use to talk to each other.</summary>
public static class Topics
{
    public const string Alerts = "sentra.alerts";

    public const string Incidents = "sentra.incidents";

    public const string Responses = "sentra.responses";
}
