using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using Sentra.Incidents.Infrastructure.Triage;

namespace Sentra.Tests.Incidents;

/// <summary>Triage duration is measured around whichever engine decides, for the pipeline dashboard (ticket 27).</summary>
public sealed class MeasuredTriageEngineTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private readonly List<(double Seconds, Dictionary<string, object?> Tags)> _measured = [];

    public MeasuredTriageEngineTests()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == MeasuredTriageEngine.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            _measured.Add((value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value))));
        _listener.Start();
    }

    [Fact]
    public async Task The_time_a_verdict_took_is_recorded_with_the_tenant_the_verdict_and_who_decided()
    {
        var incident = TestIncidents.WithOneLowAlert();
        var verdict = new Verdict(VerdictKind.Malicious, 0.9, ["A reason"]);
        var engine = new MeasuredTriageEngine(
            new StubTriageEngine(_ =>
            {
                _clock.Advance(TimeSpan.FromSeconds(3));
                return Task.FromResult(new TriageOutcome(verdict, [], TriageDecider.Rules));
            }),
            _services.GetRequiredService<IMeterFactory>(),
            _clock);

        var outcome = await engine.JudgeAsync(incident, TestContext.Current.CancellationToken);

        Assert.Equal(verdict, outcome.Verdict);
        var (seconds, tags) = Assert.Single(_measured);
        Assert.Equal(3.0, seconds);
        Assert.Equal("malicious", tags["verdict"]);
        Assert.Equal("rules", tags["decided_by"]);
        Assert.Equal(incident.TenantId.Value, tags["tenant_id"]);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }
}
