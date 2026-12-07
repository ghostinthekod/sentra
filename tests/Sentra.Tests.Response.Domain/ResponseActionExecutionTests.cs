namespace Sentra.Tests.Response.Domain;

public sealed class ResponseActionExecutionTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly AnalystId Alice = new("alice");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ten = Nine.AddHours(1);
    private const string Report = "Microsoft Graph answered 204 No Content.";

    [Fact]
    public void An_approved_action_the_executor_carried_out_is_executed_and_announces_it_with_the_executors_report()
    {
        var action = Approved();

        var result = action.RecordExecution(Report, Ten);

        Assert.Equal((ExecutionResult.Executed, ResponseActionStatus.Executed), (result, action.Status));
        Assert.Equal(
            new ResponseActionExecuted(action.Id, TenantA, action.IncidentId, action.Kind, Laptop, Report, Ten),
            action.DomainEvents.Last());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void An_execution_without_the_executors_report_is_a_programming_error(string report)
    {
        Assert.Throws<ArgumentException>(() => Approved().RecordExecution(report, Ten));
    }

    [Fact]
    public void An_action_an_analyst_approved_is_executed_like_one_the_policy_approved()
    {
        var action = Held();
        action.Approve(Alice, Nine.AddMinutes(5));

        Assert.Equal(ExecutionResult.Executed, action.RecordExecution(Report, Ten));
    }

    [Fact]
    public void A_failed_attempt_is_counted_and_leaves_the_action_approved_while_attempts_remain()
    {
        var action = Approved();

        var result = action.RecordFailedAttempt("The device did not answer.", Ten);

        Assert.Equal((ExecutionResult.AttemptFailed, ResponseActionStatus.Approved, 1), (result, action.Status, action.ExecutionAttempts));
        Assert.Equal(
            new ExecutionAttemptFailed(action.Id, TenantA, Attempt: 1, AttemptsLeft: 2, "The device did not answer.", Ten),
            action.DomainEvents.Last());
    }

    [Fact]
    public void An_action_can_still_be_executed_after_a_failed_attempt()
    {
        var action = Approved();
        action.RecordFailedAttempt("The device did not answer.", Ten);

        Assert.Equal(ExecutionResult.Executed, action.RecordExecution(Report, Ten.AddSeconds(2)));
        Assert.Equal(ResponseActionStatus.Executed, action.Status);
    }

    [Fact]
    public void The_last_attempt_allowed_that_fails_makes_the_action_failed_and_announces_it_with_the_last_reason()
    {
        var action = Approved();
        action.RecordFailedAttempt("First reason.", Ten);
        action.RecordFailedAttempt("Second reason.", Ten.AddSeconds(2));

        var result = action.RecordFailedAttempt("Last reason.", Ten.AddSeconds(6));

        Assert.Equal(3, ResponseAction.MaxExecutionAttempts);
        Assert.Equal((ExecutionResult.Failed, ResponseActionStatus.Failed, 3), (result, action.Status, action.ExecutionAttempts));
        Assert.Equal(
            [
                new ExecutionAttemptFailed(action.Id, TenantA, Attempt: 3, AttemptsLeft: 0, "Last reason.", Ten.AddSeconds(6)),
                new ResponseActionFailed(action.Id, TenantA, action.IncidentId, action.Kind, Laptop, "Last reason.", Ten.AddSeconds(6)),
            ],
            action.DomainEvents.TakeLast(2));
    }

    [Fact]
    public void An_executed_action_is_not_executed_or_failed_again()
    {
        var action = Approved();
        action.RecordExecution(Report, Ten);
        var (announced, version) = (action.DomainEvents.Count, action.Version);

        Assert.Equal(ExecutionResult.NotApproved, action.RecordExecution(Report, Ten.AddMinutes(1)));
        Assert.Equal(ExecutionResult.NotApproved, action.RecordFailedAttempt("Too late.", Ten.AddMinutes(1)));
        Assert.Equal(
            (ResponseActionStatus.Executed, announced, version, 0),
            (action.Status, action.DomainEvents.Count, action.Version, action.ExecutionAttempts));
    }

    [Fact]
    public void A_failed_action_is_not_executed_afterwards()
    {
        var action = Approved();
        for (var attempt = 0; attempt < ResponseAction.MaxExecutionAttempts; attempt++)
        {
            action.RecordFailedAttempt("The device did not answer.", Ten);
        }

        Assert.Equal(ExecutionResult.NotApproved, action.RecordExecution(Report, Ten.AddMinutes(1)));
        Assert.Equal(ResponseActionStatus.Failed, action.Status);
    }

    [Theory]
    [InlineData(GuardrailRule.Block, ResponseActionStatus.Blocked)]
    [InlineData(GuardrailRule.HoldForApproval, ResponseActionStatus.AwaitingApproval)]
    public void An_action_that_is_not_approved_is_never_executed(GuardrailRule rule, ResponseActionStatus status)
    {
        var action = Requested(new GuardrailPolicy(TenantA, rule, rule, []));

        Assert.Equal(ExecutionResult.NotApproved, action.RecordExecution(Report, Ten));
        Assert.Equal(ExecutionResult.NotApproved, action.RecordFailedAttempt("Not asked for.", Ten));
        Assert.Equal(status, action.Status);
        Assert.Single(action.DomainEvents);
    }

    [Fact]
    public void An_expired_action_is_never_executed()
    {
        var action = Held();
        action.Expire(Ten);

        Assert.Equal(ExecutionResult.NotApproved, action.RecordExecution(Report, Ten.AddMinutes(1)));
        Assert.Equal(ResponseActionStatus.Expired, action.Status);
    }

    [Fact]
    public void Every_recorded_outcome_moves_the_version_on_once()
    {
        var action = Approved();
        var before = action.Version;

        action.RecordFailedAttempt("The device did not answer.", Ten);
        action.RecordExecution(Report, Ten.AddSeconds(2));

        Assert.Equal(before + 2, action.Version);
    }

    [Fact]
    public void Only_an_approved_action_awaits_execution()
    {
        var executed = Approved();
        executed.RecordExecution(Report, Ten);
        var tried = Approved();
        tried.RecordFailedAttempt("The device did not answer.", Ten);

        Assert.True(Approved().AwaitsExecution);
        Assert.True(tried.AwaitsExecution);
        Assert.False(Held().AwaitsExecution);
        Assert.False(executed.AwaitsExecution);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_failed_attempt_has_a_reason(string blank) =>
        Assert.Throws<ArgumentException>(() => Approved().RecordFailedAttempt(blank, Ten));

    [Fact]
    public void The_policys_decision_names_no_analyst_and_an_analysts_decision_names_them()
    {
        var byPolicy = Approved();
        var byAnalyst = Held();
        byAnalyst.Approve(Alice, Ten);
        var rejected = Held();
        rejected.Reject(Alice, Ten);

        Assert.Null(Assert.IsType<ResponseActionApproved>(byPolicy.DomainEvents.Single()).DecidedBy);
        Assert.Equal(Alice, Assert.IsType<ResponseActionApproved>(byAnalyst.DomainEvents.Last()).DecidedBy);
        Assert.Equal(Alice, Assert.IsType<ResponseActionBlocked>(rejected.DomainEvents.Last()).DecidedBy);
    }

    private static ResponseAction Approved() => Requested(new GuardrailPolicy(TenantA, GuardrailRule.Approve, GuardrailRule.Approve, []));

    private static ResponseAction Held() => Requested(GuardrailPolicy.HoldEverything(TenantA));

    private static ResponseAction Requested(GuardrailPolicy policy) =>
        ResponseAction.Request(ResponseActionId.New(), new IncidentId(Guid.CreateVersion7()), Laptop, policy, Nine);
}
