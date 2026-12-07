namespace Sentra.Tests.Incidents.Domain;

public sealed class VerdictTests
{
    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void A_confidence_outside_zero_to_one_is_refused(double confidence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Verdict(VerdictKind.Benign, confidence, ["A reason"]));
    }

    [Fact]
    public void A_verdict_needs_a_reason()
    {
        Assert.Throws<ArgumentException>(() => new Verdict(VerdictKind.Benign, 0.5, []));
    }

    [Fact]
    public void Two_verdicts_with_the_same_kind_confidence_and_reasons_are_equal()
    {
        Assert.Equal(new Verdict(VerdictKind.Malicious, 0.9, ["a", "b"]), new Verdict(VerdictKind.Malicious, 0.9, ["a", "b"]));
    }

    [Theory]
    [InlineData(VerdictKind.Benign)]
    [InlineData(VerdictKind.Malicious)]
    [InlineData(VerdictKind.Suspicious)]
    public void A_verdict_below_the_confidence_threshold_is_treated_as_suspicious(VerdictKind kind)
    {
        var unsure = new Verdict(kind, 0.69, ["A reason"]);

        Assert.Equal(new Verdict(VerdictKind.Suspicious, 0.69, ["A reason"]), unsure.OrSuspiciousBelow(0.7));
    }

    [Theory]
    [InlineData(0.7)]
    [InlineData(0.95)]
    public void A_verdict_at_or_above_the_confidence_threshold_stands(double confidence)
    {
        var sure = new Verdict(VerdictKind.Benign, confidence, ["A reason"]);

        Assert.Equal(sure, sure.OrSuspiciousBelow(0.7));
    }

    [Fact]
    public void A_verdict_left_to_an_analyst_is_suspicious_and_claims_no_confidence()
    {
        Assert.Equal(new Verdict(VerdictKind.Suspicious, 0, ["The agent gave up"]), Verdict.ForAnAnalyst("The agent gave up"));
    }
}
