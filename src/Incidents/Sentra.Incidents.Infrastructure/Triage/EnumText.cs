namespace Sentra.Incidents.Infrastructure.Triage;

internal static class EnumText
{
    /// <summary>An enum value as the model reads it: its name in lower case.</summary>
    public static string Lower<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();
}
