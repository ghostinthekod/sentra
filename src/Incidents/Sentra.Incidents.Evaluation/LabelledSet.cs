using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sentra.Incidents.Evaluation;

/// <summary>The labelled incidents the triage is scored against, kept in the repository as <c>triage-cases.json</c>.</summary>
internal static class LabelledSet
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static IReadOnlyList<EvaluationCase> Load()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "triage-cases.json");
        return JsonSerializer.Deserialize<List<EvaluationCase>>(File.ReadAllText(file), Format)
            ?? throw new InvalidDataException($"{file} holds no labelled incidents.");
    }
}
