using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using Sentra.Incidents.Infrastructure.Triage;

namespace Sentra.Tests.Incidents;

/// <summary>ADR 0008: the triage agent's calls to the model and its lookups are spans, with the tokens each call used.</summary>
public sealed class AgentTracingTests : IDisposable
{
    private const string Bob = "bob@contoso.example";

    private readonly ConcurrentQueue<Activity> _spans = new();
    private readonly ActivityListener _listener;

    public AgentTracingTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AgentTriageEngine.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _spans.Enqueue,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    [Fact]
    public async Task Each_call_to_the_model_and_each_lookup_is_a_span_in_the_trace_of_the_triage()
    {
        var spans = await SpansOfATriageAsync(ScriptedModels.LooksUpSignInsOf(Bob));

        Assert.Equal(2, spans.Count(span => span.OperationName.StartsWith("chat", StringComparison.Ordinal)));
        Assert.Single(spans, span => span.OperationName == "execute_tool GetRecentSignIns");
    }

    [Fact]
    public async Task A_call_to_the_model_carries_the_tokens_it_used()
    {
        var spans = await SpansOfATriageAsync(new ReportsTokens(ScriptedModels.AnswersAtOnce(), input: 120, output: 30));

        var call = Assert.Single(spans, span => span.OperationName.StartsWith("chat", StringComparison.Ordinal));
        Assert.Equal(120L, Convert.ToInt64(call.GetTagItem("gen_ai.usage.input_tokens"), CultureInfo.InvariantCulture));
        Assert.Equal(30L, Convert.ToInt64(call.GetTagItem("gen_ai.usage.output_tokens"), CultureInfo.InvariantCulture));
    }

    // Alerts and lookups name a tenant's users: what the model was told and answered stays out of telemetry.
    [Fact]
    public async Task The_spans_hold_nothing_the_model_was_told_or_answered()
    {
        var spans = await SpansOfATriageAsync(ScriptedModels.LooksUpSignInsOf(Bob));

        var recorded = string.Join('\n', spans.SelectMany(span => span.TagObjects).Select(tag => $"{tag.Value}")
            .Concat(spans.SelectMany(span => span.Events).SelectMany(e => e.Tags).Select(tag => $"{tag.Value}")));
        Assert.NotEmpty(spans);
        Assert.All([Bob, "Lagos", "regularly"], text => Assert.DoesNotContain(text, recorded, StringComparison.Ordinal));
    }

    public void Dispose() => _listener.Dispose();

    // Tests run side by side and share the source, so only the spans under this test's own root count.
    private async Task<IReadOnlyList<Activity>> SpansOfATriageAsync(IChatClient model)
    {
        var engine = new AgentTriageEngine(
            model,
            new RecordedSignInHistory(new SignIn(TestIncidents.Nine.AddDays(-7), "Nigeria", "Lagos")),
            new RecordedIncidentHistory(),
            Options.Create(new IncidentTriageOptions()));

        using var root = new Activity("a triage").Start();
        await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);
        return [.. _spans.Where(span => span.TraceId == root.TraceId)];
    }
}

/// <summary>A model that answers as the inner one does and says how many tokens each answer used.</summary>
internal sealed class ReportsTokens(IChatClient inner, long input, long output) : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await inner.GetResponseAsync(messages, options, cancellationToken);
        response.Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output };
        return response;
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        inner.GetStreamingResponseAsync(messages, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() => inner.Dispose();
}
