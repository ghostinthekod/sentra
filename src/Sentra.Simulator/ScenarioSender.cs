using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Sentra.Simulator;

/// <summary>Posts the alerts of a scenario to the Ingestion API, the way a real alert source would.</summary>
internal sealed class ScenarioSender(HttpClient ingestionApi, TimeProvider clock)
{
    public async Task<IReadOnlyList<SentAlert>> SendAsync(string tenantId, Scenario scenario, CancellationToken ct)
    {
        var sent = new List<SentAlert>();
        foreach (var alert in scenario.Alerts)
        {
            sent.Add(await SendAsync(tenantId, alert, ct));
        }

        return sent;
    }

    private async Task<SentAlert> SendAsync(string tenantId, ScenarioAlert alert, CancellationToken ct)
    {
        var body = new
        {
            sourceAlertId = alert.SourceAlertId,
            entity = new { kind = alert.EntityKind, id = alert.EntityId },
            title = alert.Title,
            severity = alert.Severity,
            occurredAt = clock.GetUtcNow() - alert.Age,
        };
        using var response = await ingestionApi.PostAsJsonAsync($"/tenants/{Uri.EscapeDataString(tenantId)}/alerts", body, ct);
        return new SentAlert(alert.SourceAlertId, await OutcomeOfAsync(response, ct));
    }

    private static async Task<string> OutcomeOfAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            return $"refused ({(int)response.StatusCode})";
        }

        var receipt = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        return receipt!["status"]!.GetValue<string>();
    }
}

/// <summary>What the Ingestion API answered for one alert.</summary>
internal sealed record SentAlert(string SourceAlertId, string Outcome);
