using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Wolverine;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class AgentTriageWorkerTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task The_worker_records_and_announces_the_verdict_the_model_gives()
    {
        var model = new FakeChatClient("""{"verdict":"Malicious","confidence":0.95,"reasons":["Ransomware reads files this way"]}""");

        var (incident, triaged) = await TriagedByAgentAsync("tenant-agent-answers", model);

        // The rules would have called this low alert benign.
        Assert.Equal(("Open", "Malicious"), (incident.Status, incident.Verdict));
        Assert.Equal(("malicious", 0.95), (triaged.Verdict, triaged.Confidence));
        Assert.Equal(["Ransomware reads files this way"], triaged.Reasons);
        Assert.Equal("agent", triaged.DecidedBy);
    }

    [Fact]
    public async Task The_worker_records_the_verdict_of_the_rules_when_the_model_cannot_be_reached()
    {
        var model = new FakeChatClient(() => throw new HttpRequestException("Connection refused"));

        var (incident, triaged) = await TriagedByAgentAsync("tenant-agent-down", model);

        Assert.Equal(("Resolved", "Benign"), (incident.Status, incident.Verdict));
        Assert.Equal("rules", triaged.DecidedBy);
    }

    [Fact]
    public async Task The_worker_treats_a_verdict_the_model_is_unsure_of_as_suspicious()
    {
        var model = new FakeChatClient("""{"verdict":"Benign","confidence":0.4,"reasons":["Could be a backup"]}""");

        var (incident, _) = await TriagedByAgentAsync("tenant-agent-unsure", model);

        Assert.Equal(("Open", "Suspicious"), (incident.Status, incident.Verdict));
    }

    [Theory]
    [InlineData("--Incidents:Triage:Engine=Oracle", "Engine")]
    [InlineData("--Incidents:Triage:Engine=7", "Engine")]
    [InlineData("--Incidents:Triage:ConfidenceThreshold=1.5", "ConfidenceThreshold")]
    [InlineData("--Incidents:Triage:AgentTimeout=00:00:00", "AgentTimeout")]
    [InlineData("--Incidents:Triage:AgentTimeout=00:04:01", "AgentTimeout")]
    [InlineData("--Incidents:Triage:MaxLookups=21", "MaxLookups")]
    [InlineData("--Incidents:Triage:MaxLookups=-1", "MaxLookups")]
    [InlineData("--Incidents:Triage:Ollama:Model=", "Model")]
    [InlineData("--Incidents:Triage:Ollama:Endpoint=", "Endpoint")]
    [InlineData("--Incidents:Triage:Ollama:Endpoint=localhost:11434", "Endpoint")]
    [InlineData("--Incidents:Triage:Model:Provider=Oracle", "Provider")]
    [InlineData("--Incidents:Triage:Model:Provider=7", "Provider")]
    [InlineData("--Incidents:Triage:Model:Provider=Claude", "ApiKey")]
    [InlineData("--Incidents:Triage:Claude:Model=", "Model")]
    [InlineData("--Incidents:Triage:Claude:MaxOutputTokens=0", "MaxOutputTokens")]
    public async Task A_triage_setting_that_cannot_work_stops_the_worker_from_starting(string setting, string settingNamedInTheFailure)
    {
        var ct = TestContext.Current.CancellationToken;

        // A setting that cannot be read at all fails when the worker is built, an unusable value when it starts.
        var failure = await Record.ExceptionAsync(async () =>
        {
            using var misconfigured = worker.BuildWorker(PipelineWorkerFixture.Window, PipelineWorkerFixture.SettleDelay, null, setting);
            await misconfigured.StartAsync(ct);
        });

        // Two options classes that both find the setting unusable report together.
        failure = failure is AggregateException several ? several.InnerExceptions[0] : failure;
        Assert.True(failure is OptionsValidationException or InvalidOperationException, $"Started, or failed otherwise: {failure}");
        Assert.Contains(settingNamedInTheFailure, failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ollama", "ollama", "a-model-on-ollama")]
    [InlineData("Claude", "anthropic", "a-model-of-claude")]
    public void The_agents_model_is_the_one_the_settings_name(string provider, string providerOfTheClient, string model)
    {
        using var built = worker.BuildWorker(
            PipelineWorkerFixture.Window, PipelineWorkerFixture.SettleDelay, null,
            $"--Incidents:Triage:Model:Provider={provider}", "--Incidents:Triage:Claude:ApiKey=a-key-for-a-test",
            "--Incidents:Triage:Ollama:Model=a-model-on-ollama", "--Incidents:Triage:Claude:Model=a-model-of-claude");

        var client = built.Services.GetRequiredService<IChatClient>().GetService<ChatClientMetadata>();

        Assert.Equal((providerOfTheClient, model), (client?.ProviderName, client?.DefaultModelId));
    }

    [Fact]
    public async Task A_worker_whose_model_runs_on_ollama_starts_without_a_key_for_claude()
    {
        var ct = TestContext.Current.CancellationToken;
        using var withoutKey = worker.BuildWorker(
            PipelineWorkerFixture.Window, PipelineWorkerFixture.SettleDelay, null, "--Incidents:Triage:Model:Provider=Ollama");

        await withoutKey.StartAsync(ct);
        await withoutKey.StopAsync(ct);
    }

    [Fact]
    public void Handling_a_message_is_allowed_longer_than_the_agent_may_take()
    {
        using var built = worker.BuildWorker(PipelineWorkerFixture.Window, PipelineWorkerFixture.SettleDelay);

        var handlingTimeout = built.Services.GetRequiredService<WolverineOptions>().DefaultExecutionTimeout;

        Assert.True(handlingTimeout > TimeSpan.Parse(IncidentTriageOptions.MaxAgentTimeout, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The incident and its announced verdict, from a worker whose triage is done by the agent with this model.</summary>
    private async Task<(StoredIncident Incident, IncidentTriaged Triaged)> TriagedByAgentAsync(string tenantId, FakeChatClient model)
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.StopWorkerAsync(ct);
        try
        {
            using var withAgent = await worker.StartWorkerWithAgentAsync(model, ct);
            await worker.PublishAsync(LowAlert(tenantId), ct);
            var incident = Assert.Single(await worker.IncidentsOnceTriagedAsync(tenantId, expectedIncidents: 1, ct));

            // Read while this worker runs: a worker that stops may leave the announcement in its outbox for the next one.
            var triaged = Assert.Single(worker.MessagesAbout<IncidentTriaged>(Topics.Incidents, "sentra.incident-triaged", tenantId, ReadTopicFor));
            await withAgent.StopAsync(ct);
            return (incident, triaged);
        }
        finally
        {
            await worker.StartWorkerAsync(ct);
        }
    }

    private static AlertReceived LowAlert(string tenantId) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "device", "srv-backup-01",
            "Unusual volume of file reads", "low", Nine.AddMinutes(-1), Nine);
}
