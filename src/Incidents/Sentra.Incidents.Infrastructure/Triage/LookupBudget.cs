using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>
/// How many lookups the agent may still make while judging one incident, and the trail of those it made.
/// One budget per incident, shared by all its tools, so the cap holds whichever tools the model calls.
/// </summary>
internal sealed class LookupBudget(int maxLookups)
{
    private const string Refusal = "No more lookups are allowed for this incident. Give your verdict from what you know.";

    private readonly List<Lookup> _trail = [];

    private int _lookups;

    /// <summary>Every lookup the model made, in order, refused ones included.</summary>
    public IReadOnlyList<Lookup> Trail => _trail;

    /// <summary>Whether the model asked for more lookups than are allowed. Its answer then rests on less than it wanted to know.</summary>
    public bool WasRefused { get; private set; }

    /// <summary>Makes the lookup when one is still allowed, refuses it when not, and puts the lookup on the trail either way.</summary>
    public async Task<string> SpendAsync(string tool, string input, Func<CancellationToken, Task<string>> lookUp, CancellationToken ct)
    {
        var result = _lookups < maxLookups ? await MakeAsync(lookUp, ct) : Refuse();
        _trail.Add(new Lookup(tool, input, result));
        return result;
    }

    private Task<string> MakeAsync(Func<CancellationToken, Task<string>> lookUp, CancellationToken ct)
    {
        _lookups++;
        return lookUp(ct);
    }

    private string Refuse()
    {
        WasRefused = true;
        return Refusal;
    }
}
