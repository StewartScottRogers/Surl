using System.Reflection;
using System.Text.RegularExpressions;

namespace Surl.Conformance;

/// <summary>
/// The parts of determinism that are properties of the source rather than of any answer (BL-3067, FR-064): no
/// production type holds a static field that can be assigned, no production library writes to one of its static
/// read-only tables by name, and no production source reads the machine's clock, sleeps the thread or starts a delay
/// without a <see cref="TimeProvider"/>. It does not see a table changed through another variable, nor the timer of a
/// cancellation source.
/// </summary>
[TestClass]
public sealed class ProductionSourceDeterminismTests
{
    private static readonly string[] ProductionFolders = ["Application", "Cryptography", "Foundation", "Protocols"];

    private static readonly Regex MachineClockRead = new(
        @"\bDateTime(Offset)?\.(Utc)?Now\b|\bDateTime\.Today\b|\bEnvironment\.TickCount|\bStopwatch\b|\bThread\.Sleep\b",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(5));

    private static readonly Regex StaticTable = new(
        @"static readonly (?:(?:Concurrent)?(?:Dictionary|HashSet|List|Queue|Bag)<[^=;\r\n]*>|[\w.]+(?:<[^=;\r\n]*>)?\[\])\s+(?<name>\w+)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(5));

    private static readonly Regex StaticConstructor = new(
        @"^([ \t]*)static \w+\(\)\s*?\n\1\{.*?^\1\}",
        RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Singleline,
        TimeSpan.FromSeconds(5));

    // Task.Delay and PeriodicTimer themselves: a cancellation source's timer is not seen here.
    private static readonly Regex DelayStart = new(
        @"\bTask\.Delay\(|\bnew PeriodicTimer\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    [TestMethod]
    public void NoProductionType_HasAStaticFieldThatCanBeAssigned()
    {
        var assignable = ProductionAssemblies()
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.Name.StartsWith('<'))
            .SelectMany(AssignableStaticFieldsOf)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.IsEmpty(assignable, string.Join(", ", assignable));
    }

    [TestMethod]
    public void NoProductionSource_ReadsTheMachineClockOrSleeps()
    {
        var sources = ProductionSources().ToArray();
        var reads = sources
            .SelectMany(path => File.ReadLines(path).Where(IsMachineClockRead).Select(line => $"{Path.GetFileName(path)}: {line.Trim()}"))
            .ToArray();

        Assert.IsGreaterThan(500, sources.Length, "the production folders were read");
        Assert.IsEmpty(reads, string.Join(Environment.NewLine, reads));
    }

    [TestMethod]
    public void NoProductionSource_ChangesAStaticReadOnlyTable()
    {
        var changes = ProductionSources()
            .GroupBy(path => Path.GetDirectoryName(path)!)
            .SelectMany(ChangedStaticTables)
            .ToArray();

        Assert.IsEmpty(changes, string.Join(Environment.NewLine, changes));
    }

    [TestMethod]
    public void NoProductionSource_DelaysWithoutATimeProvider()
    {
        var delays = ProductionSources()
            .SelectMany(path => File.ReadLines(path).Where(IsDelayOnTheMachineClock).Select(line => $"{Path.GetFileName(path)}: {line.Trim()}"))
            .ToArray();

        Assert.IsEmpty(delays, string.Join(Environment.NewLine, delays));
    }

    // A library's static read-only collections and arrays that any of its own files writes to by name, outside the static constructor that builds them.
    private static IEnumerable<string> ChangedStaticTables(IEnumerable<string> libraryFiles)
    {
        var source = StaticConstructor.Replace(string.Join('\n', libraryFiles.Select(File.ReadAllText)), string.Empty);
        return StaticTable.Matches(source)
            .Select(match => match.Groups["name"].Value)
            .Where(name => Regex.IsMatch(
                source,
                $@"(?<![\w.]){name}(\[[^\]\r\n]*\])?\.(Add|TryAdd|Remove|TryRemove|Clear|Insert|Enqueue|Push|AddOrUpdate|GetOrAdd|AddRange|UnionWith)\(|(?<![\w.]){name}\[[^\]\r\n]*\]\s*=(?![=>])",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(5)));
    }

    // A delay or periodic timer whose line names neither a time provider nor an infinite wait.
    private static bool IsDelayOnTheMachineClock(string line) =>
        !line.TrimStart().StartsWith("//", StringComparison.Ordinal)
        && DelayStart.IsMatch(line)
        && !line.Contains("time", StringComparison.Ordinal)
        && !line.Contains("Time", StringComparison.Ordinal)
        && !line.Contains("Clock", StringComparison.Ordinal)
        && !line.Contains("Infinite", StringComparison.Ordinal);
    private static bool IsMachineClockRead(string line) =>
        !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && MachineClockRead.IsMatch(line);

    private static IEnumerable<Assembly> ProductionAssemblies() =>
        Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
            .Where(path => Path.GetFileName(path).StartsWith("Surl", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains("Tests", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom);

    // A read-only or constant field cannot be assigned; a settable static property shows as its backing field.
    private static IEnumerable<string> AssignableStaticFieldsOf(Type type) =>
        type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(field => !field.IsInitOnly && !field.IsLiteral && !field.Name.StartsWith("<>", StringComparison.Ordinal))
            .Select(field => $"{type.FullName}.{field.Name}");

    private static IEnumerable<string> ProductionSources()
    {
        var root = RepositoryRoot();
        return ProductionFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(path => IsProductionSource(Path.GetRelativePath(root, path).Replace('\\', '/')));
    }

    private static bool IsProductionSource(string relativePath) =>
        !relativePath.Contains(".UnitTests/", StringComparison.Ordinal)
        && !relativePath.Contains("/bin/", StringComparison.Ordinal)
        && !relativePath.Contains("/obj/", StringComparison.Ordinal);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Surl.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Surl.slnx is in no folder above the tests.");
        }

        return directory.FullName;
    }
}
