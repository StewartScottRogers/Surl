using System.Text.RegularExpressions;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// ADR-0229 (NFR-021), items 1 and 3: no production project turns on <c>PublishAot</c> except the two hosts that publish
/// native, none overrides <c>IsAotCompatible</c>, and no production source uses runtime code generation, dynamic assembly
/// loading, runtime type construction, trimming-warning suppression, unbounded reflection or reflection-based JSON. Every
/// non-test project and source file under <c>Application</c>, <c>Foundation</c>, <c>Protocols</c>, <c>Cryptography</c> and
/// <c>Conformance</c> is read, so a project added later is scanned the day it exists.
/// </summary>
[TestClass]
public sealed class AotPolicyTests
{
    /// <summary>
    /// True hits in production source that are not fixed yet: the file, the line's text, why it stays, and the task on the
    /// board that removes it. Each task removes its rows.
    /// </summary>
    private static readonly (string Path, string LineText, string Reason, string TaskId)[] KnownHits =
    [
    ];

    private static readonly string[] ScannedCategories = ["Application", "Foundation", "Protocols", "Cryptography", "Conformance"];

    /// <summary>The only projects that may name PublishAot.</summary>
    private static readonly string[] NativeHostProjects =
    [
        "Application/Surl.Console/Surl.Console.csproj",
        "Application/Surl.Mcp/Surl.Mcp.csproj",
    ];

    /// <summary>The Native AOT consumer of the package (ADR-0229 decision 2): a validation program, not a production library.</summary>
    private const string AotConsumerFolder = "Application/Surl.Api.AotConsumer/";

    private const string CodeGenerationFamily = "runtime code generation";
    private const string AssemblyLoadingFamily = "dynamic assembly loading";
    private const string RuntimeTypeFamily = "runtime type construction";
    private const string SuppressionFamily = "trim or AOT warning suppression";
    private const string JsonFamily = "reflection-based JSON";
    private const string RequiresAttributeFamily = "public member requiring dynamic code";

    private static readonly (string Family, Regex Pattern)[] SourceRules =
    [
        (CodeGenerationFamily, Rule(@"System\s*\.\s*Reflection\s*\.\s*Emit\b")),
        (CodeGenerationFamily, Rule(@"\bDynamicMethod\b")),
        (CodeGenerationFamily, Rule(@"\bAssemblyBuilder\b")),
        (CodeGenerationFamily, Rule(@"\bExpression\s*\.\s*Lambda[^;]*?\.\s*Compile\s*\(")),
        (CodeGenerationFamily, Rule(@"\bCSharpScript\b")),
        (AssemblyLoadingFamily, Rule(@"\bAssembly\s*\.\s*Load(From|File)?\s*\(")),
        (AssemblyLoadingFamily, Rule(@"\bAssemblyLoadContext\b")),
        (RuntimeTypeFamily, Rule(@"\bMakeGenericType\s*\(")),
        (RuntimeTypeFamily, Rule(@"\bMakeGenericMethod\s*\(")),
        (RuntimeTypeFamily, Rule(@"\bType\s*\.\s*GetType\s*\(")),
        (RuntimeTypeFamily, Rule(@"\bActivator\s*\.\s*CreateInstance\s*\(")),
        (RuntimeTypeFamily, Rule(@"\bRuntimeHelpers\s*\.\s*RunClassConstructor\b")),
        (SuppressionFamily, Rule(@"\bUnconditionalSuppressMessage\b")),
        (SuppressionFamily, Rule(@"#\s*pragma\s+warning\s+disable[^\r\n]*\bIL[23]\d{3}\b")),
        (RequiresAttributeFamily, Rule(@"\[\s*Requires(UnreferencedCode|DynamicCode)\b[^\]]*\]\s*(\[[^\]]*\]\s*)*public\b")),
    ];

    private static readonly Regex JsonCall = Rule(@"\bJsonSerializer\s*\.\s*(Serialize|Deserialize)\w*(\s*<[^(;]*>)?\s*\(");

    private static readonly Regex JsonMetadataArgument = new(@"typeinfo|context", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex XmlComment = new("<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex IsAotCompatibleElement = Rule(@"<IsAotCompatible\b[^>]*>(?<value>[^<]*)</IsAotCompatible>");

    // ----- project rules -----

    [TestMethod]
    public void Projects_OnlyTheTwoNativeHostsNamePublishAot()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var offenders = ProjectFiles(root)
            .Where(project => !NativeHostProjects.Contains(project))
            .Where(project => ProjectPublishAotNames(StripXmlComments(File.ReadAllText(Path.Combine(root, project)))))
            .ToList();

        Assert.IsEmpty(offenders, "Projects other than Surl.Console and Surl.Mcp that name PublishAot (ADR-0229 decision 1):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Projects_NoneSetsIsAotCompatibleToAnythingButTrue()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var offenders = ProjectFiles(root)
            .Where(project => ProjectOverridesIsAotCompatible(StripXmlComments(File.ReadAllText(Path.Combine(root, project)))))
            .ToList();

        Assert.IsEmpty(offenders, "Projects that set IsAotCompatible to something other than true:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void SharedBuildProps_NamesPublishAotNowhere()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var text = StripXmlComments(File.ReadAllText(Path.Combine(root, "Directory.Build.props")));

        Assert.IsFalse(ProjectPublishAotNames(text), "Directory.Build.props must never name PublishAot (ADR-0229 decision 1).");
    }

    [TestMethod]
    public void ProjectScan_ReadsTheHostsAndLibrariesButNotTestProjectsOrTheAotConsumer()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var projects = ProjectFiles(root).ToList();

        CollectionAssert.IsSubsetOf(NativeHostProjects, projects);
        Assert.IsTrue(projects.Any(project => project.StartsWith("Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/", StringComparison.Ordinal)));
        Assert.IsFalse(projects.Any(project => project.Contains(".UnitTests/", StringComparison.Ordinal)));
        Assert.IsFalse(projects.Any(project => project.StartsWith(AotConsumerFolder, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ProjectPublishAotNames_PlantedViolationAndCommentsOnly_FiresOnlyOnTheElement()
    {
        Assert.IsTrue(ProjectPublishAotNames("<Project><PropertyGroup><PublishAot>true</PublishAot></PropertyGroup></Project>"));
        Assert.IsFalse(ProjectPublishAotNames(StripXmlComments("<Project><!-- PublishAot is off here --></Project>")));
    }

    [TestMethod]
    [DataRow("<IsAotCompatible>false</IsAotCompatible>", true)]
    [DataRow("<IsAotCompatible Condition=\"'$(X)' == ''\">$(Other)</IsAotCompatible>", true)]
    [DataRow("<IsAotCompatible> true </IsAotCompatible>", false)]
    [DataRow("<OutputType>Exe</OutputType>", false)]
    public void ProjectOverridesIsAotCompatible_PlantedElement_FiresOnlyWhenNotTrue(string xml, bool expected)
    {
        Assert.AreEqual(expected, ProjectOverridesIsAotCompatible(xml));
    }

    // ----- source rules, one test per family -----

    [TestMethod]
    public void ProductionSource_UsesNoRuntimeCodeGeneration_ExceptKnownHits()
    {
        AssertNoHits(CodeGenerationFamily);
    }

    [TestMethod]
    public void ProductionSource_LoadsNoAssembliesDynamically_ExceptKnownHits()
    {
        AssertNoHits(AssemblyLoadingFamily);
    }

    [TestMethod]
    public void ProductionSource_BuildsNoTypesAtRuntime_ExceptKnownHits()
    {
        AssertNoHits(RuntimeTypeFamily);
    }

    [TestMethod]
    public void ProductionSource_SuppressesNoTrimOrAotWarning_ExceptKnownHits()
    {
        AssertNoHits(SuppressionFamily);
    }

    [TestMethod]
    public void ProductionSource_CallsJsonSerializerOnlyWithMetadata_ExceptKnownHits()
    {
        AssertNoHits(JsonFamily);
    }

    [TestMethod]
    public void ProductionSource_PutsNoRequiresAttributeOnAPublicMember_ExceptKnownHits()
    {
        AssertNoHits(RequiresAttributeFamily);
    }

    [TestMethod]
    [DataRow("var t = typeof(C).Assembly.GetType(); using System.Reflection.Emit;")]
    [DataRow("var m = new DynamicMethod(\"x\", typeof(int), null);")]
    [DataRow("AssemblyBuilder b = AssemblyBuilder.DefineDynamicAssembly(n, a);")]
    [DataRow("var f = Expression.Lambda<Func<int>>(body).Compile();")]
    [DataRow("var s = await CSharpScript.EvaluateAsync(\"1\");")]
    public void Scan_PlantedCodeGeneration_IsHit(string line)
    {
        var hits = Scan(CodeGenerationFamily, line);

        Assert.IsNotEmpty(hits);
    }

    [TestMethod]
    [DataRow("var a = Assembly.Load(name);")]
    [DataRow("var a = Assembly.LoadFrom(path);")]
    [DataRow("var a = Assembly.LoadFile(path);")]
    [DataRow("var c = new AssemblyLoadContext(\"x\");")]
    public void Scan_PlantedAssemblyLoading_IsHit(string line)
    {
        var hits = Scan(AssemblyLoadingFamily, line);

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    [DataRow("var t = open.MakeGenericType(arg);")]
    [DataRow("var m = method.MakeGenericMethod(arg);")]
    [DataRow("var t = Type.GetType(name);")]
    [DataRow("var o = Activator.CreateInstance(type);")]
    [DataRow("RuntimeHelpers.RunClassConstructor(handle);")]
    public void Scan_PlantedRuntimeTypeConstruction_IsHit(string line)
    {
        var hits = Scan(RuntimeTypeFamily, line);

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    [DataRow("[UnconditionalSuppressMessage(\"Trimming\", \"IL2026\")]")]
    [DataRow("#pragma warning disable IL2026")]
    [DataRow("#pragma warning disable CS1591, IL3050")]
    public void Scan_PlantedWarningSuppression_IsHit(string line)
    {
        var hits = Scan(SuppressionFamily, line);

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    [DataRow("var s = JsonSerializer.Serialize(value);")]
    [DataRow("var s = JsonSerializer.Serialize<Thing>(value);")]
    [DataRow("var o = JsonSerializer.Deserialize<Thing>(text, options);")]
    [DataRow("var b = JsonSerializer.SerializeToUtf8Bytes(value);")]
    public void Scan_PlantedJsonSerializerCallWithoutMetadata_IsHit(string line)
    {
        var hits = Scan(JsonFamily, line);

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    [DataRow("[RequiresUnreferencedCode(\"x\")]\npublic void M() { }")]
    [DataRow("[RequiresDynamicCode(\"x\")] [Other]\npublic static void M() { }")]
    public void Scan_PlantedRequiresAttributeOnPublicMember_IsHit(string source)
    {
        var hits = Scan(RequiresAttributeFamily, source);

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    public void Scan_PreciseNonHits_AreNotHit()
    {
        var source = string.Join('\n',
            "var o = Activator.CreateInstance<Thing>();",
            "var t = value.GetType();",
            "var n = element.GetProperty(\"a\");",
            "var s = JsonSerializer.Serialize(value, ControlJsonContext.Default.Thing);",
            "var d = JsonSerializer.Deserialize(body, typeInfo);",
            "[RequiresUnreferencedCode(\"x\")]\ninternal void M() { }",
            "#pragma warning disable CS1591",
            "var a = \"Assembly.Load(x) JsonSerializer.Serialize(y) System.Reflection.Emit\"; // Type.GetType(name)");

        var hits = SourceRules.Select(rule => rule.Family).Distinct().SelectMany(family => Scan(family, source)).ToList();

        Assert.IsEmpty(hits, string.Join(Environment.NewLine, hits));
    }

    [TestMethod]
    public void Scan_HitReportsFileLineAndText()
    {
        var hits = Scan(AssemblyLoadingFamily, "class C\n{\n    void M() => Assembly.Load(n);\n}\n");

        Assert.HasCount(1, hits);
        Assert.AreEqual("Foundation/X/C.cs", hits[0].Path);
        Assert.AreEqual(3, hits[0].Line);
        Assert.AreEqual("void M() => Assembly.Load(n);", hits[0].LineText);
        Assert.StartsWith("Foundation/X/C.cs:3:", hits[0].ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    public void SourceScan_ReadsLibrariesOfEveryCategoryButNotTestsOrBuildOutput()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var files = ProductionSourceFiles(root).ToList();

        Assert.IsTrue(files.Any(file => file.StartsWith("Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/", StringComparison.Ordinal)));
        Assert.IsTrue(files.Any(file => file.StartsWith("Foundation/Surl.Protocol.Abstractions.UnitLibrary/", StringComparison.Ordinal)));
        Assert.IsTrue(files.Any(file => file.StartsWith("Application/Surl.Control.UnitLibrary/", StringComparison.Ordinal)));
        Assert.IsTrue(files.Any(file => file.StartsWith("Cryptography/", StringComparison.Ordinal)));
        Assert.IsFalse(files.Any(file => file.Contains("/obj/", StringComparison.Ordinal) || file.Contains("/bin/", StringComparison.Ordinal)));
        Assert.IsFalse(files.Any(file => file.Contains(".UnitTests/", StringComparison.Ordinal)));
        Assert.IsFalse(files.Any(file => file.StartsWith(AotConsumerFolder, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void KnownHits_EachIsStillFoundAndNamesATaskOnTheBoard()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var hits = ScanProduction(root).ToList();

        var stale = KnownHits.Where(known => !hits.Any(hit => hit.Path == known.Path && hit.LineText == known.LineText)).ToList();
        var unowned = KnownHits.Where(known => !TaskIsOnBoard(root, known.TaskId)).ToList();

        Assert.IsEmpty(stale, "KnownHits rows the scan no longer finds; remove them.");
        Assert.IsEmpty(unowned, "KnownHits rows whose task is not on the board.");
    }

    // ----- helpers -----

    private static Regex Rule(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    private static string StripXmlComments(string xml) => XmlComment.Replace(xml, string.Empty);

    private static bool ProjectPublishAotNames(string xml) => xml.Contains("PublishAot", StringComparison.Ordinal);

    private static bool ProjectOverridesIsAotCompatible(string xml) =>
        IsAotCompatibleElement.Matches(xml).Any(match => !string.Equals(match.Groups["value"].Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));

    private static void AssertNoHits(string family)
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var hits = ScanProduction(root)
            .Where(hit => hit.Family == family)
            .Where(hit => !KnownHits.Any(known => known.Path == hit.Path && known.LineText == hit.LineText))
            .ToList();

        Assert.IsEmpty(hits, "AOT policy (ADR-0229, " + family + "); fix the code, or list a true hit in KnownHits with its follow-up task:" + Environment.NewLine + string.Join(Environment.NewLine, hits));
    }

    private static List<AotPolicyHit> Scan(string family, string source) => ScanSource("Foundation/X/C.cs", source, family).ToList();

    private static IEnumerable<AotPolicyHit> ScanProduction(string root) =>
        ProductionSourceFiles(root).SelectMany(file => ScanSource(file, File.ReadAllText(Path.Combine(root, file)), family: null));

    private static IEnumerable<AotPolicyHit> ScanSource(string path, string source, string? family)
    {
        var code = PeerDisclosureSourceScan.StripCommentsAndStrings(source);
        var lines = source.Split('\n');

        foreach (var (ruleFamily, pattern) in SourceRules.Where(rule => family is null || rule.Family == family))
        {
            foreach (Match match in pattern.Matches(code))
            {
                yield return NewHit(path, ruleFamily, code, match.Index, lines);
            }
        }

        if (family is null || family == JsonFamily)
        {
            foreach (Match match in JsonCall.Matches(code))
            {
                if (!JsonMetadataArgument.IsMatch(ArgumentsOf(code, match.Index + match.Length)))
                {
                    yield return NewHit(path, JsonFamily, code, match.Index, lines);
                }
            }
        }
    }

    private static AotPolicyHit NewHit(string path, string family, string code, int index, string[] lines)
    {
        var line = code.AsSpan(0, index).Count('\n') + 1;
        return new AotPolicyHit(path, line, family, lines[line - 1].Trim());
    }

    /// <summary>The text between an opening parenthesis (just before <paramref name="start"/>) and its closing one.</summary>
    private static string ArgumentsOf(string code, int start)
    {
        var depth = 1;
        var index = start;
        while (index < code.Length && depth > 0)
        {
            depth += code[index] == '(' ? 1 : code[index] == ')' ? -1 : 0;
            index++;
        }

        return code[start..index];
    }

    private static IEnumerable<string> ProductionSourceFiles(string root) => ProductionFiles(root, "*.cs");

    private static IEnumerable<string> ProjectFiles(string root) => ProductionFiles(root, "*.csproj");

    private static IEnumerable<string> ProductionFiles(string root, string pattern) =>
        ScannedCategories
            .Select(category => Path.Combine(root, category))
            .Where(Directory.Exists)
            .SelectMany(category => Directory.EnumerateFiles(category, pattern, SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !file.Contains("/bin/", StringComparison.Ordinal) && !file.Contains("/obj/", StringComparison.Ordinal))
            .Where(file => !file.Contains(".UnitTests/", StringComparison.Ordinal))
            .Where(file => !file.StartsWith(AotConsumerFolder, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    private static bool TaskIsOnBoard(string root, string taskId)
    {
        var board = Path.Combine(root, "Tasks");
        return new[] { "Backlog", "Doing", "Blocked", "Deferred" }
            .Select(state => Path.Combine(board, state))
            .Where(Directory.Exists)
            .Any(folder => Directory.EnumerateFiles(folder, taskId + "-*.md").Any());
    }

    private sealed record AotPolicyHit(string Path, int Line, string Family, string LineText)
    {
        public override string ToString() => Path + ":" + Line + ": " + Family + ": " + LineText;
    }
}
