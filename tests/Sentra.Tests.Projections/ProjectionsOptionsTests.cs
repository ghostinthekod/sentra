using Microsoft.Extensions.Options;
using Sentra.Projections.Host;

namespace Sentra.Tests.Projections;

public sealed class ProjectionsOptionsTests
{
    private static readonly string[] Connections = ["--ConnectionStrings:sentra=Host=nowhere", "--ConnectionStrings:kafka=nowhere:9092"];

    [Fact]
    public void A_blank_consumer_group_stops_the_worker_from_being_built()
    {
        Assert.Throws<OptionsValidationException>(() => ProjectionWorker.Build([.. Connections, "--Projections:ConsumerGroup= "]));
    }
}
