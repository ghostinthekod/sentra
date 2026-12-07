using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Sentra.Tests.Architecture;

/// <summary>
/// The dependency rules from CLAUDE.md, checked on the compiled assemblies.
/// The compiler drops references that no code uses, so these tests see real dependencies only.
/// </summary>
public sealed class DependencyRuleTests
{
    private const string Contracts = "Sentra.Contracts";

    // Telemetry setup shared by the hosts. Only a composition root may use it.
    private const string ServiceDefaults = "Sentra.ServiceDefaults";

    // ADR 0026: a host's own dead letters for an operator, the same in every host that listens to Kafka.
    private const string DeadLetters = "Sentra.DeadLetters";

    // ADR 0027: how a host signs in to its Kafka broker, the same in every host.
    private const string KafkaSignIn = "Sentra.KafkaSignIn";

    private const string Projections = "Sentra.Projections";

    // ADR 0022: the Analyst API also hosts the Projections module's read side, so the web app talks to one API.
    // Only the host composes it; the Analyst module's own projects are held to their rules above.
    private static readonly Dictionary<string, string[]> ReadSidesHostedBy = new() { ["Analyst"] = [Projections] };

    [Theory]
    [InlineData("Incidents")]
    [InlineData("Response")]
    [InlineData("Analyst")]
    public void Domain_references_only_the_base_class_library(string module)
    {
        var outsideBaseClassLibrary = ReferencesOf($"Sentra.{module}.Domain").Where(name => !IsBaseClassLibrary(name));

        Assert.Empty(outsideBaseClassLibrary);
    }

    [Theory]
    [InlineData("Incidents")]
    [InlineData("Response")]
    [InlineData("Analyst")]
    public void Application_depends_only_on_its_domain_and_the_contracts(string module)
    {
        var sentraReferences = SentraReferencesOf($"Sentra.{module}.Application");

        Assert.Subset(new HashSet<string> { $"Sentra.{module}.Domain", Contracts }, sentraReferences);
    }

    [Theory]
    [InlineData("Incidents")]
    [InlineData("Response")]
    [InlineData("Analyst")]
    public void Infrastructure_depends_only_on_its_own_module_and_the_contracts(string module)
    {
        var sentraReferences = SentraReferencesOf($"Sentra.{module}.Infrastructure");

        Assert.Subset(new HashSet<string> { $"Sentra.{module}.Application", $"Sentra.{module}.Domain", Contracts }, sentraReferences);
    }

    [Theory]
    [InlineData("Incidents")]
    [InlineData("Analyst")]
    [InlineData("Response")]
    public void Host_depends_only_on_its_own_module_and_the_contracts(string module)
    {
        var sentraReferences = SentraReferencesOf($"Sentra.{module}.Host");

        HashSet<string> allowed =
        [
            $"Sentra.{module}.Infrastructure", $"Sentra.{module}.Application", $"Sentra.{module}.Domain", Contracts, ServiceDefaults,
            DeadLetters, KafkaSignIn, .. ReadSidesHostedBy.GetValueOrDefault(module) ?? [],
        ];

        Assert.Subset(allowed, sentraReferences);
    }

    [Fact]
    public void Projection_worker_hosts_only_the_projections_module()
    {
        var sentraReferences = SentraReferencesOf("Sentra.Projections.Host");

        Assert.Subset(new HashSet<string> { Projections, Contracts, ServiceDefaults, KafkaSignIn }, sentraReferences);
    }

    [Fact]
    public void Triage_evaluation_is_a_second_composition_root_of_incidents_and_depends_on_nothing_else()
    {
        var sentraReferences = SentraReferencesOf("Sentra.Incidents.Evaluation");

        Assert.Subset(
            new HashSet<string> { "Sentra.Incidents.Infrastructure", "Sentra.Incidents.Application", "Sentra.Incidents.Domain" }, sentraReferences);
    }

    [Theory]
    [InlineData("Sentra.Ingestion")]
    [InlineData(Projections)]
    public void Thin_module_depends_only_on_the_contracts_and_the_shared_host_setup(string assembly)
    {
        var sentraReferences = SentraReferencesOf(assembly);

        Assert.Subset(new HashSet<string> { Contracts, ServiceDefaults, KafkaSignIn }, sentraReferences);
    }

    [Fact]
    public void Shared_host_setup_knows_nothing_of_sentra()
    {
        Assert.Empty(SentraReferencesOf(ServiceDefaults));
    }

    // ADR 0027: every host signs in to its Kafka broker the same way, chosen by configuration. The compiler drops an unused
    // reference, so the reference shows that the host applies it.
    [Theory]
    [InlineData("Sentra.Ingestion")]
    [InlineData("Sentra.Incidents.Host")]
    [InlineData("Sentra.Response.Host")]
    [InlineData("Sentra.Analyst.Host")]
    [InlineData("Sentra.Projections.Host")]
    public void Every_host_that_talks_to_kafka_signs_in_through_the_shared_setup(string host)
    {
        Assert.Contains(KafkaSignIn, SentraReferencesOf(host));
    }

    [Fact]
    public void Shared_kafka_sign_in_knows_nothing_of_sentra()
    {
        Assert.Empty(SentraReferencesOf(KafkaSignIn));
    }

    [Fact]
    public void Shared_dead_letter_endpoints_know_no_module()
    {
        Assert.Subset(new HashSet<string> { ServiceDefaults }, SentraReferencesOf(DeadLetters));
    }

    [Fact]
    public void Simulator_is_an_outside_alert_source_and_references_nothing_of_sentra()
    {
        Assert.Empty(SentraReferencesOf("Sentra.Simulator"));
    }

    [Fact]
    public void Contracts_depend_on_no_module()
    {
        Assert.Empty(SentraReferencesOf(Contracts));
    }

    private static HashSet<string> SentraReferencesOf(string assemblyName) =>
        [.. ReferencesOf(assemblyName).Where(name => name.StartsWith("Sentra.", StringComparison.Ordinal))];

    // Reads the assembly's metadata from its file instead of loading it: nothing needs to run,
    // and Windows Smart App Control can refuse to load a freshly built assembly.
    private static List<string> ReferencesOf(string assemblyName)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, $"{assemblyName}.dll"));
        using var image = new PEReader(file);
        var metadata = image.GetMetadataReader();

        return [.. metadata.AssemblyReferences.Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))];
    }

    // The base class library is what ships in the .NET shared framework. A name test would not do:
    // NuGet packages such as System.Reactive also start with "System.".
    private static bool IsBaseClassLibrary(string assemblyName) =>
        File.Exists(Path.Combine(SharedFrameworkDirectory, $"{assemblyName}.dll"));

    private static string SharedFrameworkDirectory { get; } = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
}
