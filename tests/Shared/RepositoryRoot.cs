namespace Sentra.Tests.Shared;

/// <summary>Where the checkout is, for tests that read a file kept outside their own project.</summary>
internal static class RepositoryRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(System.IO.Path.Combine(folder.FullName, "Sentra.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository root, the folder with Sentra.slnx, was not found.");
    }
}
