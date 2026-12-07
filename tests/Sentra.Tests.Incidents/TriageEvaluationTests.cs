using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using Sentra.Incidents.Evaluation;

namespace Sentra.Tests.Incidents;

public sealed class TriageEvaluationTests : IDisposable
{
    private const string ByOllama = "--Incidents:Triage:Model:Provider=Ollama";

    private readonly StringWriter _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public void The_labelled_set_holds_incidents_of_every_verdict_each_under_its_own_name()
    {
        var cases = LabelledSet.Load();

        Assert.True(cases.Count >= 8, $"Only {cases.Count} labelled incidents.");
        Assert.Equal(cases.Count, cases.Select(labelled => labelled.Name).Distinct().Count());
        Assert.Equal(Enum.GetValues<VerdictKind>(), cases.Select(labelled => labelled.Expected).Distinct().Order());
        Assert.All(cases, labelled => Assert.NotEmpty(labelled.ToIncident().Alerts));

        // A lookup is answered by entity, so two labelled incidents about one entity would read each other's history.
        Assert.Equal(cases.Count, cases.Select(labelled => labelled.Entity.Id).Distinct().Count());
    }

    [Fact]
    public void A_labelled_incident_whose_alert_falls_outside_its_incident_is_refused_by_name()
    {
        var labelled = new EvaluationCase(
            "spread-over-two-days", VerdictKind.Benign, new CaseEntity(EntityKind.User, "bob"),
            [new CaseAlert("The first alert", Severity.Low, MinutesBefore: 5), new CaseAlert("A day and more later", Severity.Low, MinutesBefore: -1500)]);

        var refusal = Assert.Throws<InvalidDataException>(() => labelled.ToIncident());

        Assert.Contains("A day and more later", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("spread-over-two-days", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_report_gives_the_score_per_verdict_and_lists_the_misses()
    {
        // The stub calls everything benign.
        var evaluator = new TriageEvaluator(StubTriageEngine.OfVerdict(_ => Task.FromResult(Benign(0.9))));

        var report = await evaluator.EvaluateAsync(
            [Case("quiet-server", VerdictKind.Benign), Case("odd-sign-in", VerdictKind.Suspicious), Case("ransomware", VerdictKind.Malicious)],
            TestContext.Current.CancellationToken);
        report.WriteTo(_output);

        Assert.All(
            ["Benign      1 of 1", "Suspicious  0 of 1", "Malicious   0 of 1", "All         1 of 3",
                "odd-sign-in: expected Suspicious, got Benign (0.90)", "ransomware: expected Malicious, got Benign (0.90)"],
            line => Assert.Contains(line, $"{_output}", StringComparison.Ordinal));
        Assert.DoesNotContain("quiet-server", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_incident_the_engine_fails_on_is_a_miss_that_says_why()
    {
        var evaluator = new TriageEvaluator(
            StubTriageEngine.OfVerdict(_ => throw new HttpRequestException("The model is not there")));

        var report = await evaluator.EvaluateAsync([Case("quiet-server", VerdictKind.Benign)], TestContext.Current.CancellationToken);
        report.WriteTo(_output);

        Assert.Contains("quiet-server: expected Benign, got no verdict (The model is not there)", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_being_asked_for_the_agent_the_rules_are_scored_and_no_model_is_called()
    {
        var model = ScriptedModels.AnswersAtOnce();

        var exitCode = await Run(model).RunAsync([ByOllama], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Empty(model.Requests);
        Assert.Contains("judged by the rules", $"{_output}", StringComparison.Ordinal);
        Assert.Contains($"All         ", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Asked_for_the_agent_it_says_what_the_run_will_cost_and_sends_nothing_unless_the_developer_agrees()
    {
        var model = ScriptedModels.AnswersAtOnce();
        var claude = new NamedModel(model, "anthropic", "claude-haiku-5-5");

        var exitCode = await Run(claude, answer: "n").RunAsync(["--agent", ByOllama], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Empty(model.Requests);
        Assert.All(
            [$"{LabelledSet.Load().Count} incidents", "claude-haiku-5-5", "about $", "if every incident uses all its lookups", "not a ceiling", "Continue? [y/N]", "Nothing was sent."],
            part => Assert.Contains(part, $"{_output}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task No_cost_is_named_for_a_model_other_than_the_one_the_prices_are_for()
    {
        var dearer = new NamedModel(ScriptedModels.AnswersAtOnce(), "anthropic", "claude-opus-5-5");

        await Run(dearer, answer: "n").RunAsync(["--agent", ByOllama], TestContext.Current.CancellationToken);

        Assert.Contains("claude-opus-5-5", $"{_output}", StringComparison.Ordinal);
        Assert.Contains("No price per token is known", $"{_output}", StringComparison.Ordinal);
        Assert.DoesNotContain("$", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_price_that_is_missing_stops_the_run_before_anything_is_sent()
    {
        var model = ScriptedModels.AnswersAtOnce();
        var claude = new NamedModel(model, "anthropic", "claude-haiku-5-5");

        var exitCode = await Run(claude).RunAsync(
            ["--agent", "--yes", ByOllama, "--Evaluation:InputPricePerMillionTokens=0"], TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Empty(model.Requests);
        Assert.Contains("InputPricePerMillionTokens", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_answer_at_all_sends_nothing()
    {
        var model = ScriptedModels.AnswersAtOnce();

        await Run(model, answer: string.Empty).RunAsync(["--agent", ByOllama], TestContext.Current.CancellationToken);

        Assert.Empty(model.Requests);
        Assert.Contains("Nothing was sent.", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lookup_about_somebody_else_than_the_labelled_incidents_entity_finds_nothing()
    {
        var labelled = Case("usual-travel", VerdictKind.Benign) with
        {
            SignIns = [new CaseSignIn(DaysBefore: 7, "Nigeria", "Lagos")],
        };
        var histories = new CaseHistories([labelled]);
        await using var services = AgentSetup.Build(
            [ByOllama], histories, with => with.AddSingleton<IChatClient>(ScriptedModels.LooksUpSignInsOf("somebody-else")));

        var report = await new TriageEvaluator(AgentSetup.Engine(services))
            .EvaluateAsync([labelled], TestContext.Current.CancellationToken);

        // The scripted model calls the incident benign only when the looked-up history shows Nigeria.
        Assert.Equal(VerdictKind.Suspicious, Assert.Single(report.Results).Verdict?.Kind);
    }

    [Theory]
    [InlineData("y", new[] { "--agent" })]
    [InlineData("", new[] { "--agent", "--yes" })]
    public async Task Once_the_developer_agrees_every_labelled_incident_is_judged_by_the_agent(string answer, string[] flags)
    {
        var model = ScriptedModels.AnswersAtOnce();

        await Run(model, answer).RunAsync([.. flags, ByOllama], TestContext.Current.CancellationToken);

        Assert.Equal(LabelledSet.Load().Count, model.Requests.Count);
        var printed = $"{_output}";
        Assert.Contains("judged by the agent", printed, StringComparison.Ordinal);
        Assert.True(
            printed.IndexOf("no cost is estimated", StringComparison.Ordinal) < printed.IndexOf("judged by the agent", StringComparison.Ordinal),
            $"The cost is not stated before the run: {printed}");
    }

    [Fact]
    public async Task The_agents_lookups_are_answered_from_the_history_of_the_labelled_incident()
    {
        var labelled = Case("usual-travel", VerdictKind.Benign) with
        {
            SignIns = [new CaseSignIn(DaysBefore: 7, "Nigeria", "Lagos")],
        };
        var histories = new CaseHistories([labelled]);
        await using var services = AgentSetup.Build([ByOllama], histories, with => with.AddSingleton<IChatClient>(ScriptedModels.LooksUpSignInsOf("bob")));

        var report = await new TriageEvaluator(AgentSetup.Engine(services))
            .EvaluateAsync([labelled], TestContext.Current.CancellationToken);

        // The scripted model calls the incident benign only when the looked-up history shows Nigeria.
        Assert.Equal(VerdictKind.Benign, Assert.Single(report.Results).Verdict?.Kind);
    }

    [Fact]
    public async Task A_verdict_the_agent_is_unsure_of_counts_as_suspicious_as_it_does_in_the_worker()
    {
        var unsure = new FakeChatClient("""{"verdict":"Benign","confidence":0.4,"reasons":["Could be a backup"]}""");
        await using var services = AgentSetup.Build([ByOllama], new CaseHistories([]), with => with.AddSingleton<IChatClient>(unsure));

        var report = await new TriageEvaluator(AgentSetup.Engine(services))
            .EvaluateAsync([Case("quiet-server", VerdictKind.Benign)], TestContext.Current.CancellationToken);

        Assert.Equal(VerdictKind.Suspicious, Assert.Single(report.Results).Verdict?.Kind);
    }

    [Fact]
    public async Task An_agent_that_takes_longer_than_it_is_allowed_has_missed_the_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider();
        var slow = StubTriageEngine.OfVerdict(async agentMayRun =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, agentMayRun);
            return Benign(0.9);
        });
        var scored = new ScoredAgent(slow, new IncidentTriageOptions { AgentTimeout = TimeSpan.FromSeconds(30) }, clock);
        var evaluating = new TriageEvaluator(scored).EvaluateAsync([Case("quiet-server", VerdictKind.Benign)], ct);

        clock.Advance(TimeSpan.FromSeconds(30));
        var report = await evaluating.WaitAsync(TimeSpan.FromSeconds(5), ct);
        report.WriteTo(_output);

        Assert.Contains("quiet-server: expected Benign, got no verdict (The agent took longer than 00:00:30)", $"{_output}", StringComparison.Ordinal);
    }

    [Fact]
    public void The_cost_is_estimated_from_the_incidents_the_requests_each_may_take_and_the_price_per_token()
    {
        var prices = new EvaluationOptions
        {
            InputPricePerMillionTokens = 1m,
            OutputPricePerMillionTokens = 5m,
            InputTokensPerRequest = 1000,
            OutputTokensPerRequest = 200,
            TypicalRequestsPerIncident = 2,
        };

        var estimate = CostEstimate.For(incidents: 10, maxLookups: 5, prices);

        // One request: 1000 x $1 + 200 x $5 per million = $0.002. Typical: 10 x 2 requests. With every lookup: 10 x (5 lookups + 2) requests.
        Assert.Equal((0.04m, 0.14m), (estimate.Typical, estimate.WithEveryLookup));
    }

    [Fact]
    public async Task An_argument_it_does_not_know_is_refused_with_the_usage()
    {
        var exitCode = await Run(ScriptedModels.AnswersAtOnce()).RunAsync(["--fast"], TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage:", $"{_output}", StringComparison.Ordinal);
    }

    private EvaluationRun Run(IChatClient model, string answer = "") =>
        new(_output, new StringReader(answer), services => services.AddSingleton(model));

    private static Verdict Benign(double confidence) => new(VerdictKind.Benign, confidence, ["Nothing to see"]);

    private static EvaluationCase Case(string name, VerdictKind expected) =>
        new(name, expected, new CaseEntity(EntityKind.User, "bob"), [new CaseAlert("Sign-in from Lagos, Nigeria", Severity.Medium, MinutesBefore: 5)]);
}

/// <summary>A chat client that says which provider and model it is, as the real clients do.</summary>
internal sealed class NamedModel(IChatClient inner, string provider, string model) : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        inner.GetResponseAsync(messages, options, cancellationToken);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        inner.GetStreamingResponseAsync(messages, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(ChatClientMetadata) ? new ChatClientMetadata(provider, null, model) : null;

    public void Dispose() => inner.Dispose();
}
