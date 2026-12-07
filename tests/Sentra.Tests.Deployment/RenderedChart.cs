using System.Diagnostics;
using YamlDotNet.RepresentationModel;

namespace Sentra.Tests.Deployment;

/// <summary>
/// Sentra's Helm chart as <c>helm template</c> renders it (ADR 0028): the objects a cluster would be given, read without
/// a cluster.
/// </summary>
internal sealed class RenderedChart
{
    private readonly IReadOnlyList<YamlMappingNode> _objects;

    private RenderedChart(IReadOnlyList<YamlMappingNode> objects) => _objects = objects;

    public static string ChartFolder { get; } = Path.Combine(RepositoryRoot(), "deploy", "helm", "sentra");

    /// <summary>Renders the chart with these extra <c>helm template</c> arguments.</summary>
    public static async Task<RenderedChart> RenderAsync(params string[] arguments)
    {
        var (exitCode, output, errors) = await HelmTemplateAsync(arguments);
        Assert.True(exitCode == 0, $"helm template failed: {errors}");

        var stream = new YamlStream();
        stream.Load(new StringReader(output));
        return new RenderedChart([.. stream.Documents.Select(document => document.RootNode).OfType<YamlMappingNode>()]);
    }

    /// <summary>Renders the chart with arguments it must refuse, and returns why it refused.</summary>
    public static async Task<string> RenderFailureAsync(params string[] arguments)
    {
        var (exitCode, _, errors) = await HelmTemplateAsync(arguments);
        Assert.True(exitCode != 0, "helm template rendered what it should have refused.");
        return errors;
    }

    private static async Task<(int ExitCode, string Output, string Errors)> HelmTemplateAsync(string[] arguments)
    {
        var helm = new ProcessStartInfo("helm") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in (string[])["template", "sentra", ChartFolder, "--namespace", "sentra", .. arguments])
        {
            helm.ArgumentList.Add(argument);
        }

        using var process = Process.Start(helm) ?? throw new InvalidOperationException("helm could not be started.");
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output, await errors);
    }

    public IEnumerable<YamlMappingNode> OfKind(string kind) => _objects.Where(item => Text(item, "kind") == kind);

    public YamlMappingNode Named(string kind, string name) =>
        OfKind(kind).Single(item => Text(item, "metadata", "name") == name);

    /// <summary>The text at this path of keys, or null where the path ends early.</summary>
    public static string? Text(YamlNode node, params string[] path) => At(node, path) is YamlScalarNode scalar ? scalar.Value : null;

    public static YamlNode? At(YamlNode node, params string[] path)
    {
        YamlNode? current = node;
        foreach (var key in path)
        {
            current = current is YamlMappingNode mapping && mapping.Children.TryGetValue(new YamlScalarNode(key), out var next) ? next : null;
        }

        return current;
    }

    public static IEnumerable<YamlNode> Items(YamlNode node, params string[] path) =>
        At(node, path) is YamlSequenceNode sequence ? sequence.Children : [];

    public static YamlMappingNode FirstContainer(YamlMappingNode deployment) =>
        (YamlMappingNode)Items(deployment, "spec", "template", "spec", "containers").First();

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Sentra.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
