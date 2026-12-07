namespace Sentra.Simulator;

/// <summary>
/// The scenarios the simulator can send. Source alert ids are fixed, so sending a scenario twice to one tenant
/// sends duplicates.
/// </summary>
internal static class ScenarioCatalogue
{
    private const string User = "user";
    private const string Device = "device";

    public static IReadOnlyList<Scenario> All { get; } =
    [
        new("phishing",
            "A user opens a phishing mail, signs in on the fake page, and a mailbox rule starts forwarding their mail.",
            [
                new("phishing-1", User, "alice@contoso.example", "Phishing mail delivered and opened", "medium", Minutes(12)),
                new("phishing-2", User, "alice@contoso.example", "Credentials entered on a known phishing page", "high", Minutes(9)),
                new("phishing-3", User, "alice@contoso.example", "Inbox rule forwards all mail to an external address", "high", Minutes(4)),
            ]),
        new("impossible-travel",
            "One user signs in from two countries within minutes of each other.",
            [
                new("impossible-travel-1", User, "bob@contoso.example", "Sign-in from Zurich, Switzerland", "low", Minutes(20)),
                new("impossible-travel-2", User, "bob@contoso.example", "Sign-in from Lagos, Nigeria", "medium", Minutes(8)),
            ]),
        new("false-positive",
            "A backup agent on a server is flagged again and again for reading many files.",
            [
                new("false-positive-1", Device, "srv-backup-01", "Unusual volume of file reads", "low", Minutes(30)),
                new("false-positive-2", Device, "srv-backup-01", "Unusual volume of file reads", "low", Minutes(20)),
                new("false-positive-3", Device, "srv-backup-01", "Unusual volume of file reads", "low", Minutes(10)),
            ]),
    ];

    public static Scenario? Find(string name) =>
        All.FirstOrDefault(scenario => scenario.Name == name);

    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);
}
