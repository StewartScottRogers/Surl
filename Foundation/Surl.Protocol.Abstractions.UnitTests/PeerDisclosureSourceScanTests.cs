namespace Surl.Protocol.Abstractions;

/// <summary>
/// Layer 1 of ADR-0207 (NFR-019): no production code under <c>Protocols/</c> or <c>Foundation/</c> puts exception text,
/// a user name or a build-varying version where a peer could be sent it. Every non-test <c>*.cs</c> of every
/// <c>*.UnitLibrary</c> is read, so a server added later is scanned the day it exists.
/// </summary>
[TestClass]
public sealed class PeerDisclosureSourceScanTests
{
    /// <summary>
    /// Hits today's code has that are not fixed yet: the file, the rule as the hit names it, and the task on the board
    /// that removes it. Each task removes its rows.
    /// </summary>
    private static readonly (string Path, string Rule, string TaskId)[] KnownHits =
    [
    ];

    private const string AbstractionsFolder = "Foundation/Surl.Protocol.Abstractions.UnitLibrary/";

    private static readonly string[] ScannedCategories = ["Protocols", "Foundation"];

    [TestMethod]
    public void ProductionCode_HasNoPeerBoundExceptionTextUserNameOrVersion_ExceptKnownHits()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var hits = ScanProduction(root)
            .Where(hit => !KnownHits.Any(known => known.Path == hit.Path && known.Rule == hit.Rule))
            .Where(hit => !PeerDisclosureExceptionTextSites.All.Any(site => site.Path == hit.Path && site.Rule == hit.Rule))
            .ToList();

        Assert.IsEmpty(hits, "Peer-bound disclosure (ADR-0207 layer 1; a place that reads exception text needs a row in PeerDisclosureExceptionTextSites, Amendment 4):" + Environment.NewLine + string.Join(Environment.NewLine, hits));
    }

    [TestMethod]
    public void ExceptionTextSites_EachIsStillFoundAndNamesAProofProjectThatPlantsPeerSecrets()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var hits = ScanProduction(root).ToList();

        var stale = PeerDisclosureExceptionTextSites.All.Where(site => !hits.Any(hit => hit.Path == site.Path && hit.Rule == site.Rule)).ToList();
        var unproven = PeerDisclosureExceptionTextSites.All.Where(site => !ProofProjectPlantsPeerSecrets(root, site.ProofProject)).ToList();
        var duplicated = PeerDisclosureExceptionTextSites.All.GroupBy(site => (site.Path, site.Member)).Where(group => group.Count() > 1).ToList();

        Assert.IsEmpty(stale, "PeerDisclosureExceptionTextSites rows the scan no longer finds; remove them.");
        Assert.IsEmpty(unproven, "PeerDisclosureExceptionTextSites rows whose proof project has no PeerDisclosureTests that uses PlantedPeerSecrets.");
        Assert.IsEmpty(duplicated, "PeerDisclosureExceptionTextSites rows listed twice.");
    }

    [TestMethod]
    public void ProofProjectPlantsPeerSecrets_ProjectWithAndWithoutTheClass_IsTrueAndFalse()
    {
        var root = Path.Combine(Path.GetTempPath(), "surl-proof-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "With"));
            Directory.CreateDirectory(Path.Combine(root, "Without"));
            File.WriteAllText(Path.Combine(root, "With", "PeerDisclosureTests.cs"), "class PeerDisclosureTests { string s = PlantedPeerSecrets.Message; }");
            File.WriteAllText(Path.Combine(root, "Without", "PeerDisclosureTests.cs"), "class PeerDisclosureTests { }");

            Assert.IsTrue(ProofProjectPlantsPeerSecrets(root, "With"));
            Assert.IsFalse(ProofProjectPlantsPeerSecrets(root, "Without"));
            Assert.IsFalse(ProofProjectPlantsPeerSecrets(root, "Missing"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Scan_ExceptionTextMovedIntoAHelperTakingTheException_IsHitNamingTheHelper()
    {
        var source = "class C\n{\n    private static string StorageFailureText(Exception failure) => failure.Message;\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Protocols/X/C.cs", source);

        Assert.HasCount(1, hits);
        Assert.AreEqual("exception value in StorageFailureText", hits[0].Rule);
        Assert.AreEqual(3, hits[0].Line);
    }

    [TestMethod]
    public void Scan_ExceptionTextMovedIntoAConstructorOrFactoryFromTheCause_IsHit()
    {
        var source = "class LoadException : Exception\n{\n    public static LoadException Because(string path, Exception cause) => new(path, cause.Message, cause);\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Protocols/X/C.cs", source);

        Assert.HasCount(1, hits);
        Assert.AreEqual("exception value in Because", hits[0].Rule);
    }

    [TestMethod]
    public void Scan_ExceptionClassThatExposesItsMessageOrCarriesAString_IsHitAtTheMember()
    {
        var source = "internal sealed class Ended(string reason) : Exception(reason)\n{\n    public string Reason => Message;\n    public string Fault { get; } = reason;\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Protocols/X/C.cs", source);

        CollectionAssert.AreEquivalent(new[] { "exception value in Reason", "exception value in Fault" }, hits.Select(hit => hit.Rule).ToArray());
    }

    [TestMethod]
    public void Scan_PlantedPeerBoundWriteOfExceptionTextRoutedThroughAPropertyAndAHelper_IsHit()
    {
        var source = "class Failure(Exception cause) : Exception\n{\n    public string Text { get; } = cause.Message;\n}\n"
            + "class Server\n{\n    void M() { try { } catch (Failure failure) { Send(failure.Text); } }\n    string Describe(Exception problem) => $\"500 {problem.InnerException?.Message}\";\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Protocols/X/C.cs", source);

        Assert.IsTrue(hits.Any(hit => hit.Line == 3), "the property that stores the cause's text");
        Assert.IsTrue(hits.Any(hit => hit.Line == 8), "the helper that formats the exception for a reply");
    }

    [TestMethod]
    public void Scan_ExceptionTextInsideTheOperatorsLogStatement_IsNotHit()
    {
        var source = "class C(IExchangeLog log)\n{\n    void Note(Exception failure) => log.Write(failure.Message);\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("a.cs", source);

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void Scan_PropertyPatternVariableOnAFailureProperty_IsFollowed()
    {
        var source = "class C\n{\n    string M(Result r) => r switch { { Failure: { } failure } => failure.Message, _ => null };\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("a.cs", source);

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    public void Scan_AStringPropertyOutsideAnExceptionClass_IsNotHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "class Named\n{\n    public string Reason => Message;\n}\n");

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void KnownHits_EachIsStillFoundAndNamesATaskOnTheBoard()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var hits = ScanProduction(root).ToList();

        var stale = KnownHits.Where(known => !hits.Any(hit => hit.Path == known.Path && hit.Rule == known.Rule)).ToList();
        var unowned = KnownHits.Where(known => !TaskIsOnBoard(root, known.TaskId)).ToList();

        Assert.IsEmpty(stale, "KnownHits rows the scan no longer finds; remove them.");
        Assert.IsEmpty(unowned, "KnownHits rows whose task is not on the board.");
    }

    [TestMethod]
    public void ProductionScan_ReadsLibrariesOfBothCategories()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var files = ProductionSourceFiles(root).ToList();

        Assert.IsTrue(files.Any(file => file.StartsWith("Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/", StringComparison.Ordinal)));
        Assert.IsTrue(files.Any(file => file.StartsWith("Foundation/Surl.Protocol.Abstractions.UnitLibrary/", StringComparison.Ordinal)));
        Assert.IsFalse(files.Any(file => file.Contains("/obj/", StringComparison.Ordinal) || file.Contains("/bin/", StringComparison.Ordinal)));
        Assert.IsFalse(files.Any(file => file.Contains(".UnitTests/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void TaskIsOnBoard_TaskInAnOpenFolder_IsTrueAndDoneOrMissingIsFalse()
    {
        var root = Path.Combine(Path.GetTempPath(), "surl-board-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Tasks", "Backlog"));
            Directory.CreateDirectory(Path.Combine(root, "Tasks", "Done"));
            File.WriteAllText(Path.Combine(root, "Tasks", "Backlog", "BL-9001-open.md"), "x");
            File.WriteAllText(Path.Combine(root, "Tasks", "Done", "BL-9002-closed.md"), "x");

            Assert.IsTrue(TaskIsOnBoard(root, "BL-9001"));
            Assert.IsFalse(TaskIsOnBoard(root, "BL-9002"));
            Assert.IsFalse(TaskIsOnBoard(root, "BL-9003"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("Message")]
    [DataRow("ToString()")]
    [DataRow("StackTrace")]
    [DataRow("GetType()")]
    [DataRow("Source")]
    [DataRow("InnerException")]
    public void Scan_CatchVariableMember_IsHitWithFileAndLine(string member)
    {
        var source = "class C\n{\n    void M()\n    {\n        try { }\n        catch (Exception ex)\n        {\n            var text = ex." + member + ";\n        }\n    }\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Protocols/X/C.cs", source);

        Assert.HasCount(1, hits);
        Assert.AreEqual("Protocols/X/C.cs", hits[0].Path);
        Assert.AreEqual(8, hits[0].Line);
        Assert.StartsWith("Protocols/X/C.cs:8:", hits[0].ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    public void Scan_CatchVariableInterpolated_IsHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "try { } catch (IOException e) { Send($\"500 {e}\"); }");

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    public void Scan_CatchVariableInterpolatedWithFormat_IsHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "try { } catch (IOException e) { Send($\"500 {e,5}\"); }");

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    public void Scan_CatchVariableConcatenated_IsHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "try { } catch (Exception e)\n{\n    Send(\"500 \" + e);\n}\n");

        Assert.HasCount(1, hits);
        Assert.AreEqual(3, hits[0].Line);
    }

    [TestMethod]
    public void Scan_CatchVariableInExceptionFilter_IsHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "try { } catch (Exception e) when (e.Message.Length > 0) { }");

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    public void Scan_CatchWithoutVariableOrWithDiscard_IsNotHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "try { } catch (IOException) { Send(\"550 failed\"); } catch (Exception _) { }");

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void Scan_BareMessageOutsideACatch_IsNotHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "class C { string M(S2ErrorBody body) => body.Message; }");

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void Scan_ExceptionNamedVariableUsedAfterTheCatchBlock_IsHitAsAnExceptionValue()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "try { } catch (Exception ex) { Log(); }\nvar ex = new Thing();\nvar t = ex.Message;");

        Assert.HasCount(1, hits);
        Assert.StartsWith(PeerDisclosureSourceScan.ExceptionValueRulePrefix, hits[0].Rule, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("Environment.UserName")]
    [DataRow("Environment.UserDomainName")]
    [DataRow("Environment.MachineName")]
    [DataRow("Environment.Version")]
    [DataRow("Environment.OSVersion")]
    [DataRow("RuntimeInformation.OSDescription")]
    [DataRow("FileVersionInfo.GetVersionInfo(\"x\")")]
    [DataRow("typeof(C).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()")]
    [DataRow("typeof(C).Assembly.GetName().Version")]
    [DataRow("Marshal.GetLastPInvokeErrorMessage()")]
    public void Scan_ForbiddenApiAnywhere_IsHitWithFileAndLine(string use)
    {
        var source = "class C\n{\n    object M() => " + use + ";\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Foundation/X/C.cs", source);

        Assert.HasCount(1, hits);
        Assert.AreEqual(3, hits[0].Line);
        Assert.StartsWith("Foundation/X/C.cs:3:", hits[0].ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    public void Scan_ForbiddenNamesInCommentsAndStrings_AreNotHit()
    {
        var source = "// Environment.UserName\n/* Environment.MachineName\n */\nvar a = \"Environment.Version\";\nvar b = @\"RuntimeInformation.X \"\"q\"\"\";\nvar c = $\"\"\"Environment.OSVersion {1}\"\"\";\nvar d = '\\'';\n";

        var hits = PeerDisclosureSourceScan.Scan("a.cs", source);

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void Scan_ForbiddenApiInsideAnInterpolationHole_IsHit()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "var a = $\"v {Environment.Version:N}\";\nvar b = $@\"x {{literal}} {Environment.MachineName}\";");

        Assert.HasCount(2, hits);
    }

    [TestMethod]
    public void Scan_UseInsideAStatementCallingTheExchangeLog_IsTheOperatorsAndNotHit()
    {
        var source = "class C(IExchangeLog log)\n{\n    void M()\n    {\n        try { }\n        catch (Exception ex)\n        {\n            log.Write(ex.Message);\n        }\n    }\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("a.cs", source);

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void Scan_UseNextToTheExchangeLogButNotInItsStatement_IsHit()
    {
        var source = "class C(IExchangeLog log)\n{\n    void M()\n    {\n        try { }\n        catch (Exception ex)\n        {\n            log.Write(\"failed\");\n            Send(ex.Message);\n        }\n    }\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("a.cs", source);

        Assert.HasCount(1, hits);
        Assert.AreEqual(9, hits[0].Line);
    }

    [TestMethod]
    public void Scan_ALogThatIsNotAnExchangeLog_IsNotExempt()
    {
        var hits = PeerDisclosureSourceScan.Scan("a.cs", "class C(ILogger log) { void M() { try { } catch (Exception ex) { log.Write(ex.Message); } } }");

        Assert.HasCount(1, hits);
    }

    [TestMethod]
    public void Scan_UseInsideAStatementCallingTheContextsLogProperty_IsTheOperatorsAndNotHit()
    {
        var source = "class C { void M(ExchangeContext context) { try { } catch (Exception ex) { context.Log.Note($\"failed: {ex.Message}\"); } } }";

        var withProperty = PeerDisclosureSourceScan.Scan("a.cs", source, ["Log"]);
        var withoutProperty = PeerDisclosureSourceScan.Scan("a.cs", source);

        Assert.IsEmpty(withProperty);
        Assert.HasCount(1, withoutProperty);
    }

    [TestMethod]
    public void ExchangeLogProperties_ReadsCapitalisedIExchangeLogDeclarationsOnly()
    {
        var sources = new[] { "record ExchangeContext(long Id,\n    IExchangeLog Log,\n    int X);", "interface F { IExchangeLog Create(long id); void M(IExchangeLog log); }" };

        var names = PeerDisclosureSourceScan.ExchangeLogProperties(sources);

        CollectionAssert.AreEqual(new[] { "Log" }, names.ToArray());
    }

    [TestMethod]
    public void Scan_VersionInTheMcpServerInfoMemberOfTheMcpIdentityFile_IsExempt()
    {
        var source = "public static class McpServerIdentity\n{\n    public static McpServerInfo CreateServerInfo(string v)\n    {\n        return new McpServerInfo(Environment.Version.ToString());\n    }\n}\n";

        var hits = PeerDisclosureSourceScan.Scan(PeerDisclosureSourceScan.McpVersionExemptPath, source);

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void Scan_VersionInAnotherMemberOfTheMcpIdentityFile_IsHit()
    {
        var source = "public static class McpServerIdentity\n{\n    public static McpServerInfo CreateServerInfo(string v) => null;\n\n    public static string Other() => Environment.Version.ToString();\n}\n";

        var hits = PeerDisclosureSourceScan.Scan(PeerDisclosureSourceScan.McpVersionExemptPath, source);

        Assert.HasCount(1, hits);
        Assert.AreEqual(5, hits[0].Line);
    }

    [TestMethod]
    public void Scan_VersionInACreateServerInfoOfAnotherFile_IsHit()
    {
        var source = "public static class OtherIdentity\n{\n    public static McpServerInfo CreateServerInfo(string v) => new(Environment.Version.ToString());\n}\n";

        var hits = PeerDisclosureSourceScan.Scan("Protocols/Http/Surl.Extended.Protocol.Other.UnitLibrary/OtherIdentity.cs", source);

        Assert.HasCount(1, hits);
    }

    private static IEnumerable<PeerDisclosureHit> ScanProduction(string root)
    {
        var files = ProductionSourceFiles(root).ToList();
        var logProperties = PeerDisclosureSourceScan.ExchangeLogProperties(
            files.Where(file => file.StartsWith(AbstractionsFolder, StringComparison.Ordinal)).Select(file => File.ReadAllText(Path.Combine(root, file))));
        return files.SelectMany(file => PeerDisclosureSourceScan.Scan(file, File.ReadAllText(Path.Combine(root, file)), logProperties));
    }

    private static IEnumerable<string> ProductionSourceFiles(string root) =>
        ScannedCategories
            .Select(category => Path.Combine(root, category))
            .Where(Directory.Exists)
            .SelectMany(category => Directory.EnumerateDirectories(category, "*", SearchOption.AllDirectories))
            .Where(directory => directory.EndsWith(".UnitLibrary", StringComparison.Ordinal))
            .SelectMany(library => Directory.EnumerateFiles(library, "*.cs", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !file.Contains("/bin/", StringComparison.Ordinal) && !file.Contains("/obj/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    private static bool ProofProjectPlantsPeerSecrets(string root, string proofProject)
    {
        var file = Path.Combine(root, proofProject, "PeerDisclosureTests.cs");
        return File.Exists(file) && File.ReadAllText(file).Contains("PlantedPeerSecrets", StringComparison.Ordinal);
    }

    private static bool TaskIsOnBoard(string root, string taskId)
    {
        var board = Path.Combine(root, "Tasks");
        return new[] { "Backlog", "Doing", "Blocked", "Deferred" }
            .Select(state => Path.Combine(board, state))
            .Where(Directory.Exists)
            .Any(folder => Directory.EnumerateFiles(folder, taskId + "-*.md").Any());
    }
}
