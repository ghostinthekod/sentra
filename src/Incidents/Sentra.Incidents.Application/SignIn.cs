namespace Sentra.Incidents.Application;

/// <summary>One sign-in of a user: when, and from where.</summary>
public sealed record SignIn(DateTimeOffset At, string Country, string City);
