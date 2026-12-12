namespace Surl.Composition.UnitTests;

/// <summary>
/// ADR-0218 decision 5: <c>surl</c> never writes, reads or deletes the Windows registry, in any host, so a Hyper-V service
/// the owner has not registered is refused and never registered for them. This reads the source of every project that
/// serves a VM socket and fails when one names a registry type (BL-2847).
/// </summary>
[TestClass]
public sealed class VmSocketNeverTouchesTheRegistryTests
{
    private static readonly string[] Projects =
    [
        "Foundation/Surl.Networking.UnitLibrary",
        "Foundation/Surl.Protocol.Abstractions.UnitLibrary",
        "Foundation/Surl.Output.UnitLibrary",
        "Application/Surl.Cli.UnitLibrary",
        "Application/Surl.Composition.UnitLibrary",
        "Application/Surl.Api",
        "Application/Surl.Mcp.UnitLibrary",
        "Application/Surl.Mcp",
        "Application/Surl.Console",
    ];

    private static readonly string[] RegistryTypeNames = ["Microsoft.Win32", "RegistryKey", "RegistryHive", "Registry.LocalMachine", "Registry.CurrentUser"];

    [TestMethod]
    public void Source_OfEveryProjectThatServesAVmSocket_NamesNoRegistryType()
    {
        var root = FindRepositoryRoot();

        var offenders = Projects
            .SelectMany(project => SourceFilesOf(Path.Combine(root, project)))
            .Where(file => RegistryTypeNames.Any(name => File.ReadAllText(file).Contains(name, StringComparison.Ordinal)))
            .ToArray();

        Assert.IsEmpty(offenders, "These files name a registry type: " + string.Join(", ", offenders));
    }

    [TestMethod]
    public void Source_OfTheProjectsRead_IsFound() =>
        Assert.IsTrue(Projects.All(project => SourceFilesOf(Path.Combine(FindRepositoryRoot(), project)).Any()));

    private static IEnumerable<string> SourceFilesOf(string project) =>
        Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Surl.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Surl.slnx was not found above the test output directory.");
    }
}
