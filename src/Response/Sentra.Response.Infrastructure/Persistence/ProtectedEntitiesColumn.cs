using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Persistence;

/// <summary>
/// A policy's protected entities as one JSON array on the policy's row: they are read and written with the policy
/// and never queried on their own.
/// </summary>
internal static class ProtectedEntitiesColumn
{
    public static ValueConverter<List<Entity>, string> Converter { get; } = new(entities => ToJson(entities), json => FromJson(json));

    public static ValueComparer<List<Entity>> Comparer { get; } = new(
        (left, right) => left!.SequenceEqual(right!),
        entities => entities.Aggregate(0, (hash, entity) => HashCode.Combine(hash, entity.GetHashCode())),
        entities => entities.ToList());

    private static string ToJson(List<Entity> entities) =>
        JsonSerializer.Serialize(entities.Select(entity => new Stored(entity.Kind.ToString(), entity.Id)));

    private static List<Entity> FromJson(string json) =>
        [.. JsonSerializer.Deserialize<List<Stored>>(json)!.Select(stored => new Entity(Enum.Parse<EntityKind>(stored.Kind), stored.Id))];

    private sealed record Stored(string Kind, string Id);
}
