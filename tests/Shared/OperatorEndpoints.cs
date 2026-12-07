using System.Net.Http.Json;

namespace Sentra.Tests.Shared;

/// <summary>A dead letter as a host's operator endpoint lists it.</summary>
internal sealed record ListedDeadLetter(Guid Id, string MessageType, string ExceptionType, string Reason, DateTimeOffset SentAt);

/// <summary>
/// The operator endpoints of a worker host started by a test, reached with a <see cref="WorkerHttp"/> client (ADR 0026).
/// </summary>
internal static class OperatorEndpoints
{
    public static async Task<IReadOnlyList<ListedDeadLetter>> DeadLettersAsync(HttpClient worker, CancellationToken ct) =>
        (await worker.GetFromJsonAsync<List<ListedDeadLetter>>("/dead-letters", ct))!;

    /// <summary>Asks for the dead letters until one has this text in its reason, and returns it.</summary>
    public static async Task<ListedDeadLetter> DeadLetterAboutAsync(HttpClient worker, string text, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            var found = (await DeadLettersAsync(worker, ct)).FirstOrDefault(letter => letter.Reason.Contains(text, StringComparison.Ordinal));
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"No dead letter about '{text}' after 90 seconds.");
    }

    public static Task<HttpResponseMessage> ReplayAsync(HttpClient worker, Guid id, CancellationToken ct) =>
        worker.PostAsync(new Uri($"/dead-letters/{id}/replay", UriKind.Relative), content: null, ct);
}
