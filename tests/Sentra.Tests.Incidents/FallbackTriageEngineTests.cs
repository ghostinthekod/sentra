using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Tests.Incidents;

public sealed class FallbackTriageEngineTests
{
    private static readonly Verdict OfTheAgent = new(VerdictKind.Malicious, 0.9, ["The agent's reason"]);
    private static readonly Verdict OfTheRules = new(VerdictKind.Benign, 0.8, ["The rules' reason"]);

    private static readonly TimeSpan AgentTimeout = TimeSpan.FromSeconds(30);

    private readonly CollectedLogs _logs = new();
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public async Task The_agents_verdict_is_the_verdict_when_the_agent_answers()
    {
        var engine = Engine(StubTriageEngine.OfVerdict(_ => Task.FromResult(OfTheAgent)));

        Assert.Equal(OfTheAgent, (await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken)).Verdict);
        Assert.Empty(_logs.Entries);
    }

    [Fact]
    public async Task The_rules_decide_and_a_warning_is_logged_when_the_agent_fails()
    {
        var incident = TestIncidents.WithOneLowAlert();
        var engine = Engine(StubTriageEngine.OfVerdict(_ => throw new HttpRequestException("The model is not there")));

        Assert.Equal(OfTheRules, (await engine.JudgeAsync(incident, TestContext.Current.CancellationToken)).Verdict);
        var warning = Assert.Single(_logs.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.IsType<HttpRequestException>(warning.Exception);
        Assert.Contains(incident.Id.Value.ToString(), warning.Message, StringComparison.Ordinal);
        Assert.Contains(incident.TenantId.Value, warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_rules_decide_and_a_warning_is_logged_when_the_agent_takes_longer_than_allowed()
    {
        var ct = TestContext.Current.CancellationToken;
        var engine = Engine(StubTriageEngine.OfVerdict(async agentMayRun =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, agentMayRun);
            return OfTheAgent;
        }));
        var judging = engine.JudgeAsync(TestIncidents.WithOneLowAlert(), ct);

        _clock.Advance(AgentTimeout);

        // The test moves the clock; if the engine waited on the machine's clock instead, this would take the full timeout.
        Assert.Equal(OfTheRules, (await judging.WaitAsync(TimeSpan.FromSeconds(5), ct)).Verdict);
        Assert.Equal(LogLevel.Warning, Assert.Single(_logs.Entries).Level);
    }

    [Fact]
    public async Task The_agent_is_not_cut_short_before_its_time_is_up()
    {
        var ct = TestContext.Current.CancellationToken;
        var answer = new TaskCompletionSource<Verdict>(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = Engine(StubTriageEngine.OfVerdict(agentMayRun => answer.Task.WaitAsync(agentMayRun)));
        var judging = engine.JudgeAsync(TestIncidents.WithOneLowAlert(), ct);

        _clock.Advance(AgentTimeout - TimeSpan.FromMilliseconds(1));
        answer.SetResult(OfTheAgent);

        Assert.Equal(OfTheAgent, (await judging.WaitAsync(TimeSpan.FromSeconds(5), ct)).Verdict);
    }

    [Fact]
    public async Task A_triage_that_is_cancelled_gives_no_verdict_at_all()
    {
        using var cancelled = new CancellationTokenSource();
        var engine = Engine(StubTriageEngine.OfVerdict(async ct =>
        {
            await cancelled.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return OfTheAgent;
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.JudgeAsync(TestIncidents.WithOneLowAlert(), cancelled.Token));
        Assert.Empty(_logs.Entries);
    }

    [Fact]
    public async Task An_answer_the_agent_gives_after_the_caller_gave_up_is_not_taken()
    {
        using var cancelled = new CancellationTokenSource();
        var engine = Engine(StubTriageEngine.OfVerdict(async _ =>
        {
            await cancelled.CancelAsync();
            return OfTheAgent;
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.JudgeAsync(TestIncidents.WithOneLowAlert(), cancelled.Token));
    }

    [Fact]
    public async Task An_agents_verdict_below_the_confidence_threshold_is_treated_as_suspicious()
    {
        var unsure = new Verdict(VerdictKind.Benign, 0.5, ["Probably nothing"]);
        var engine = Engine(StubTriageEngine.OfVerdict(_ => Task.FromResult(unsure)), confidenceThreshold: 0.7);

        var verdict = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal(new Verdict(VerdictKind.Suspicious, 0.5, ["Probably nothing"]), verdict.Verdict);
    }

    [Fact]
    public async Task The_agents_trail_comes_with_its_verdict_also_when_the_verdict_is_lowered()
    {
        var lookup = new Lookup("GetRecentSignIns", "{}", "[]");
        var unsure = new TriageOutcome(new Verdict(VerdictKind.Benign, 0.5, ["Probably nothing"]), [lookup], TriageDecider.Agent);
        var engine = Engine(new StubTriageEngine(_ => Task.FromResult(unsure)), confidenceThreshold: 0.7);

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal((VerdictKind.Suspicious, lookup), (outcome.Verdict.Kind, Assert.Single(outcome.Trail)));
    }

    [Fact]
    public async Task The_rules_verdict_stands_whatever_its_confidence()
    {
        var engine = Engine(StubTriageEngine.OfVerdict(_ => throw new HttpRequestException("The model is not there")), confidenceThreshold: 0.95);

        Assert.Equal(OfTheRules, (await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken)).Verdict);
    }

    private FallbackTriageEngine Engine(ITriageEngine agent, double confidenceThreshold = 0.7) =>
        new(
            agent,
            StubTriageEngine.OfVerdict(_ => Task.FromResult(OfTheRules)),
            Options.Create(new IncidentTriageOptions
            {
                AgentTimeout = AgentTimeout,
                ConfidenceThreshold = confidenceThreshold,
            }),
            _clock,
            _logs.For<FallbackTriageEngine>());
}

internal sealed class StubTriageEngine(Func<CancellationToken, Task<TriageOutcome>> judge) : ITriageEngine
{
    public static StubTriageEngine OfVerdict(Func<CancellationToken, Task<Verdict>> judge) =>
        new(async ct => new TriageOutcome(await judge(ct), [], TriageDecider.Agent));

    public Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct) => judge(ct);
}

internal static class TestIncidents
{
    public static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public static Incident WithOneLowAlert() => With(new IncidentAlert(
        new AlertId(Guid.CreateVersion7()), "Unusual volume of file reads", Severity.Low, Nine.AddMinutes(-1), Nine));

    public static Incident With(IncidentAlert first, params IncidentAlert[] others)
    {
        var incident = Incident.Open(
            IncidentId.New(), new TenantId("tenant-a"), new Entity(EntityKind.Device, "srv-backup-01"), first, TimeSpan.FromMinutes(30));
        Assert.All(others, alert => Assert.True(incident.TryAdd(alert)));
        return incident;
    }
}

internal sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

/// <summary>Keeps what is logged, so a test can read it.</summary>
internal sealed class CollectedLogs
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries => _entries;

    public ILogger<T> For<T>() => new Collector<T>(_entries);

    private sealed class Collector<T>(List<LogEntry> entries) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
    }
}
