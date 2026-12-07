using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using Sentra.Incidents.Infrastructure.Triage;

namespace Sentra.Tests.Incidents;

public sealed class AgentSignInLookupTests
{
    private const string Bob = "bob@contoso.example";

    private readonly RecordedSignInHistory _history = new(new SignIn(TestIncidents.Nine.AddDays(-7), "Nigeria", "Lagos"));

    [Fact]
    public async Task The_model_is_offered_a_lookup_of_recent_sign_ins_that_takes_a_user_and_no_tenant()
    {
        var model = ScriptedModels.AnswersAtOnce();

        await Engine(model).JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        var tool = Assert.Single(Assert.Single(model.Requests).Options!.Tools!.Cast<AIFunction>(), tool => tool.Name == "GetRecentSignIns");
        var parameters = tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name);
        Assert.Equal(["userId"], parameters);
    }

    [Fact]
    public async Task A_lookup_reads_the_sign_ins_of_the_incidents_tenant_from_before_its_first_alert_occurred()
    {
        var incident = TestIncidents.WithOneLowAlert();

        await Engine(ScriptedModels.LooksUpSignInsOf(Bob)).JudgeAsync(incident, TestContext.Current.CancellationToken);

        // Later sign-ins are the ones the alerts are about, and must not count as the user's habit.
        Assert.Equal([(incident.TenantId, Bob, incident.FirstOccurrence)], _history.Asked);
    }

    [Fact]
    public async Task The_model_decides_with_the_sign_ins_it_looked_up()
    {
        var engine = Engine(ScriptedModels.LooksUpSignInsOf(Bob));

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        // The scripted model calls the incident benign only when the looked-up history shows Nigeria.
        Assert.Equal(VerdictKind.Benign, outcome.Verdict.Kind);
    }

    [Fact]
    public async Task Each_lookup_and_its_result_are_the_agents_trail()
    {
        var engine = Engine(ScriptedModels.LooksUpSignInsOf(Bob));

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        var call = Assert.Single(outcome.Trail);
        Assert.Equal("GetRecentSignIns", call.Tool);
        Assert.Equal(Bob, JsonDocument.Parse(call.Input).RootElement.GetProperty("userId").GetString());
        var signIn = Assert.Single(JsonDocument.Parse(call.Result).RootElement.EnumerateArray());
        Assert.Equal(("Nigeria", "Lagos"), (signIn.GetProperty("country").GetString(), signIn.GetProperty("city").GetString()));
    }

    [Fact]
    public async Task An_answer_without_a_lookup_has_no_trail()
    {
        var outcome = await Engine(ScriptedModels.AnswersAtOnce())
            .JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Empty(outcome.Trail);
        Assert.Empty(_history.Asked);
    }

    [Fact]
    public async Task A_model_that_keeps_looking_up_is_stopped_at_the_cap_and_the_incident_is_left_to_an_analyst()
    {
        var model = ScriptedModels.NeverStopsLookingUp(Bob);

        // The rules would call this incident of one low alert benign, and it would resolve unseen.
        var outcome = await Engine(model, maxLookups: 2).JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal((VerdictKind.Suspicious, 0.0), (outcome.Verdict.Kind, outcome.Verdict.Confidence));
        Assert.Contains("2 lookups", Assert.Single(outcome.Verdict.Reasons), StringComparison.Ordinal);
        Assert.Equal(2, _history.Asked.Count);

        // Two lookups, one refused, and a last request for the verdict.
        Assert.Equal(4, model.Requests.Count);
    }

    [Fact]
    public async Task A_refused_lookup_is_on_the_trail_with_the_refusal_as_its_result()
    {
        var engine = Engine(ScriptedModels.NeverStopsLookingUp(Bob), maxLookups: 2);

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal(3, outcome.Trail.Count);
        Assert.All(outcome.Trail.Take(2), call => Assert.Contains("Lagos", call.Result, StringComparison.Ordinal));
        Assert.Contains("No more lookups", outcome.Trail[2].Result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_benign_answer_after_a_refused_lookup_is_not_taken_and_the_incident_is_left_to_an_analyst()
    {
        var engine = Engine(ScriptedModels.SaysBenignOnceRefused(Bob), maxLookups: 1);

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal(VerdictKind.Suspicious, outcome.Verdict.Kind);
    }

    [Fact]
    public async Task An_agent_that_runs_out_of_time_after_a_refused_lookup_leaves_the_incident_to_an_analyst_and_not_to_the_rules()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider();
        var settings = Options.Create(new IncidentTriageOptions { MaxLookups = 1, AgentTimeout = TimeSpan.FromSeconds(30) });
        var agent = new AgentTriageEngine(new HangsOnceRefused(ScriptedModels.NeverStopsLookingUp(Bob)), _history, new RecordedIncidentHistory(), settings);
        var engine = new FallbackTriageEngine(agent, new RuleBasedTriageEngine(), settings, clock, NullLogger<FallbackTriageEngine>.Instance);

        // The rules would call this incident of one low alert benign, and it would resolve unseen.
        var judging = engine.JudgeAsync(TestIncidents.WithOneLowAlert(), ct);
        clock.Advance(TimeSpan.FromSeconds(30));
        var outcome = await judging.WaitAsync(TimeSpan.FromSeconds(5), ct);

        Assert.Equal((VerdictKind.Suspicious, 0.0), (outcome.Verdict.Kind, outcome.Verdict.Confidence));
        Assert.Equal(2, outcome.Trail.Count);
    }

    [Fact]
    public async Task Five_lookups_are_allowed_unless_the_settings_say_otherwise()
    {
        var engine = new AgentTriageEngine(ScriptedModels.NeverStopsLookingUp(Bob), _history, new RecordedIncidentHistory(), Options.Create(new IncidentTriageOptions()));

        await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal(5, _history.Asked.Count);
    }

    [Fact]
    public async Task A_lookup_that_fails_fails_the_triage()
    {
        var engine = new AgentTriageEngine(
            ScriptedModels.LooksUpSignInsOf(Bob), new BrokenSignInHistory(), new RecordedIncidentHistory(), Options.Create(new IncidentTriageOptions()));

        var failure = await Assert.ThrowsAnyAsync<Exception>(
            () => engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken));

        Assert.Contains("The history is not there", $"{failure}", StringComparison.Ordinal);
    }

    private AgentTriageEngine Engine(IChatClient model, int maxLookups = 5) =>
        new(model, _history, new RecordedIncidentHistory(), Options.Create(new IncidentTriageOptions { MaxLookups = maxLookups }));
}

/// <summary>A sign-in history that answers every question the same way and remembers who was asked about.</summary>
internal sealed class RecordedSignInHistory(params SignIn[] signIns) : ISignInHistory
{
    private readonly List<(TenantId TenantId, string UserId, DateTimeOffset Before)> _asked = [];

    public IReadOnlyList<(TenantId TenantId, string UserId, DateTimeOffset Before)> Asked => _asked;

    public Task<IReadOnlyList<SignIn>> RecentAsync(TenantId tenantId, string userId, DateTimeOffset before, CancellationToken ct)
    {
        _asked.Add((tenantId, userId, before));
        return Task.FromResult<IReadOnlyList<SignIn>>(signIns);
    }
}

/// <summary>A model that answers as the inner one does until a lookup is refused, and then never answers.</summary>
internal sealed class HangsOnceRefused(IChatClient inner) : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var asked = messages.ToList();
        if (asked.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Any(WasRefused))
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        return await inner.GetResponseAsync(asked, options, cancellationToken);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        inner.GetStreamingResponseAsync(messages, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() => inner.Dispose();

    private static bool WasRefused(FunctionResultContent result) => $"{result.Result}".Contains("No more lookups", StringComparison.Ordinal);
}

internal sealed class BrokenSignInHistory : ISignInHistory
{
    public Task<IReadOnlyList<SignIn>> RecentAsync(TenantId tenantId, string userId, DateTimeOffset before, CancellationToken ct) =>
        throw new InvalidOperationException("The history is not there");
}

/// <summary>Chat clients that behave as a model would, by a fixed script.</summary>
internal static class ScriptedModels
{
    private const string Benign = """{"verdict":"Benign","confidence":0.9,"reasons":["The user signs in from Nigeria regularly"]}""";
    private const string Malicious = """{"verdict":"Malicious","confidence":0.9,"reasons":["The entity was attacked before"]}""";
    private const string Suspicious = """{"verdict":"Suspicious","confidence":0.8,"reasons":["No earlier sign-in from Nigeria"]}""";

    public static FakeChatClient AnswersAtOnce() => new(Suspicious);

    /// <summary>Looks up the user's sign-ins once, then calls the incident benign when they show Nigeria and suspicious when not.</summary>
    public static FakeChatClient LooksUpSignInsOf(string userId) => new(messages =>
    {
        var results = ResultsIn(messages);
        return results.Count == 0
            ? LookUp(userId, "call-1")
            : new ChatMessage(ChatRole.Assistant, results[0].Contains("Nigeria", StringComparison.Ordinal) ? Benign : Suspicious);
    });

    public static FakeChatClient NeverStopsLookingUp(string userId) => new(messages => LookUp(userId, $"call-{ResultsIn(messages).Count + 1}"));

    /// <summary>Looks up until a lookup is refused, then calls the incident benign.</summary>
    public static FakeChatClient SaysBenignOnceRefused(string userId) => new(messages =>
    {
        var results = ResultsIn(messages);
        return results.Any(result => result.Contains("No more lookups", StringComparison.Ordinal))
            ? new ChatMessage(ChatRole.Assistant, Benign)
            : LookUp(userId, $"call-{results.Count + 1}");
    });

    /// <summary>Looks up one user and then another, then answers.</summary>
    public static FakeChatClient LooksUpTwo(string firstUserId, string secondUserId) => new(messages => ResultsIn(messages).Count switch
    {
        0 => LookUp(firstUserId, "call-1"),
        1 => LookUp(secondUserId, "call-2"),
        _ => new ChatMessage(ChatRole.Assistant, Suspicious),
    });

    /// <summary>Looks up the entity's past incidents once, then calls the incident malicious when one of them was, and benign when not.</summary>
    public static FakeChatClient LooksUpPastIncidents() => new(messages =>
    {
        var results = ResultsIn(messages);
        return results.Count == 0
            ? LookUpPastIncidents("call-1")
            : new ChatMessage(ChatRole.Assistant, results[0].Contains("malicious", StringComparison.Ordinal) ? Malicious : Benign);
    });

    /// <summary>Never answers: looks up past incidents, then the user's sign-ins, and so on.</summary>
    public static FakeChatClient AlternatesLookups(string userId) => new(messages =>
    {
        var made = ResultsIn(messages).Count;
        return made % 2 == 0 ? LookUpPastIncidents($"call-{made + 1}") : LookUp(userId, $"call-{made + 1}");
    });

    private static ChatMessage LookUp(string userId, string callId) =>
        new(ChatRole.Assistant, [new FunctionCallContent(callId, "GetRecentSignIns", new Dictionary<string, object?> { ["userId"] = userId })]);

    private static ChatMessage LookUpPastIncidents(string callId) =>
        new(ChatRole.Assistant, [new FunctionCallContent(callId, "GetPastIncidents", new Dictionary<string, object?>())]);

    private static List<string> ResultsIn(IReadOnlyList<ChatMessage> messages) =>
        [.. messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Select(result => $"{result.Result}")];
}
