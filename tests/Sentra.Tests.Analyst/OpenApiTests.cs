using Sentra.Tests.Shared;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class OpenApiTests(AnalystApi api)
{
    [Fact]
    public async Task The_description_the_web_app_generates_its_client_from_is_the_one_the_api_serves()
    {
        var (served, checkedIn) = await OpenApiSnapshot.ReadAsync(api.Client, "analyst.json", TestContext.Current.CancellationToken);

        Assert.Contains("/tenants/{tenantId}/incidents", served, StringComparison.Ordinal);
        Assert.Equal(served, checkedIn);
    }
}
