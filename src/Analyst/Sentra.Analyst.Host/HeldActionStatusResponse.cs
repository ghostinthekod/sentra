using System.Text.Json.Serialization;

namespace Sentra.Analyst.Host;

/// <summary>
/// Where a held response action stands, in the words the API's callers read. An enum rather than a string, so the
/// API description lists the words and a caller can rely on them.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<HeldActionStatusResponse>))]
internal enum HeldActionStatusResponse
{
    [JsonStringEnumMemberName("awaiting-approval")]
    AwaitingApproval,

    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("rejected")]
    Rejected,

    [JsonStringEnumMemberName("expired")]
    Expired,
}
