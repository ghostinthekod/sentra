using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace Sentra.Spikes.Wolverine;

/// <summary>One PostgreSQL and one Kafka container shared by the tests of a class.</summary>
public sealed class Containers : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();

    public string PostgresConnectionString => _postgres.GetConnectionString();

    public string KafkaBootstrapServers => _kafka.GetBootstrapAddress();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _kafka.StartAsync());
    }

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }
}
