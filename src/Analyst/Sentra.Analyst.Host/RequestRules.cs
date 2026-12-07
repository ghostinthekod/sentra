using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>What a request about a tenant's escalations or held response actions must name, answered as validation errors per field.</summary>
internal static class RequestRules
{
    public static Dictionary<string, string[]> Broken(string tenantId)
    {
        var errors = new Dictionary<string, string[]>();
        if (!TenantId.IsValid(tenantId))
        {
            errors["tenantId"] = [$"A tenant id is not blank and has at most {TenantId.MaxLength} characters."];
        }

        return errors;
    }

    public static Dictionary<string, string[]> Broken(string tenantId, string? analyst)
    {
        var errors = Broken(tenantId);

        if (!AnalystId.IsValid(analyst))
        {
            errors["analyst"] = [$"An analyst id is not blank and has at most {AnalystId.MaxLength} characters."];
        }

        return errors;
    }

    public static Dictionary<string, string[]> Broken(string tenantId, string? analyst, string? outcome)
    {
        var errors = Broken(tenantId, analyst);
        if (OutcomeText.Parse(outcome) is null)
        {
            errors["outcome"] = [$"An outcome is '{OutcomeText.TruePositive}' or '{OutcomeText.FalsePositive}'."];
        }

        return errors;
    }
}
