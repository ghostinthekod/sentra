using System.Text.Json;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Analyst;

/// <summary>The hub messages the web app listens for, read from the list its feeds are opened with.</summary>
internal static class WebAppHubMessages
{
    private static readonly Lazy<Dictionary<string, string[]>> Lists = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, string[]>>(
            File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "Sentra.Web", "src", "live", "hubMessages.json")))
        ?? throw new InvalidOperationException("The web app's list of hub messages is empty."));

    public static string[] Incidents => Lists.Value["incidents"];

    public static string[] Approvals => Lists.Value["approvals"];
}
