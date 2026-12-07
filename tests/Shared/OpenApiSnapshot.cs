namespace Sentra.Tests.Shared;

/// <summary>
/// The OpenAPI description an API serves, compared with the copy checked in for the web app, whose client types are
/// generated from that copy. Run the tests with SENTRA_UPDATE_OPENAPI=1 to write the copy anew after changing an endpoint.
/// </summary>
internal static class OpenApiSnapshot
{
    private const string UpdateSwitch = "SENTRA_UPDATE_OPENAPI";

    public static async Task<(string Served, string CheckedIn)> ReadAsync(HttpClient api, string fileName, CancellationToken ct)
    {
        var served = Normalised(await api.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), ct));
        var path = Path.Combine(RepositoryRoot.Path, "src", "Sentra.Web", "openapi", fileName);
        if (Environment.GetEnvironmentVariable(UpdateSwitch) == "1")
        {
            await File.WriteAllTextAsync(path, served, ct);
        }

        var checkedIn = File.Exists(path) ? Normalised(await File.ReadAllTextAsync(path, ct)) : string.Empty;
        return (served, checkedIn);
    }

    private static string Normalised(string json) => json.ReplaceLineEndings("\n").TrimEnd() + "\n";

}
