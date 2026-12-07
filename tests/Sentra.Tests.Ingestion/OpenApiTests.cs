using Sentra.Tests.Shared;

namespace Sentra.Tests.Ingestion;

public sealed class OpenApiTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    [Fact]
    public async Task The_description_the_web_app_generates_its_client_from_is_the_one_the_api_serves()
    {
        var (served, checkedIn) = await OpenApiSnapshot.ReadAsync(api.Client, "ingestion.json", TestContext.Current.CancellationToken);

        Assert.Contains("/tenants/{tenantId}/alerts", served, StringComparison.Ordinal);
        Assert.Equal(served, checkedIn);
    }
}
