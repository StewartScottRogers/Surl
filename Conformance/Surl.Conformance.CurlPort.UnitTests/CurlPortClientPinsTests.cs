namespace Surl.Conformance.CurlPort;

[TestClass]
public sealed class CurlPortClientPinsTests
{
    private const string Sha256 = "1111111111111111111111111111111111111111111111111111111111111111";

    [TestMethod]
    [TestCategory("Integration")]
    public void Parse_RepositoryPinFiles_ShareNoSha256WithUpstreamCurlBuilds()
    {
        var root = PinnedUpstreamCurl.RepositoryRoot();
        var upstream = UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(root, UpstreamCurlBuildPins.FileName)));
        var port = CurlPortClientPins.Parse(File.ReadAllText(Path.Combine(root, CurlPortClientPins.FileName)));

        var shared = upstream.Select(pin => pin.Sha256)
            .Intersect(port.Select(pin => pin.Sha256), StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.IsEmpty(shared, $"These SHA-256s are pinned as both upstream curl and the Curl port: {string.Join(", ", shared)}.");
    }

    [TestMethod]
    public void Parse_CompleteEntry_ReadsEveryField()
    {
        var pins = CurlPortClientPins.Parse(Builds(Entry()));

        Assert.HasCount(1, pins);
        var pin = pins[0];
        Assert.AreEqual("win-x64", pin.Platform);
        Assert.AreEqual("%LOCALAPPDATA%/Surl/curl-port/abc/curl.exe", pin.Path);
        Assert.AreEqual(Sha256, pin.Sha256);
        Assert.AreEqual("abc", pin.Commit);
        Assert.AreEqual("dotnet publish Curl.Console", pin.PublishCommand);
        Assert.AreEqual("2026-11-04", pin.Published);
    }

    [TestMethod]
    public void Parse_SeveralEntries_KeepsFileOrder()
    {
        var pins = CurlPortClientPins.Parse(Builds(Entry(platform: "win-x64"), Entry(platform: "linux-x64")));

        CollectionAssert.AreEqual(new[] { "win-x64", "linux-x64" }, pins.Select(pin => pin.Platform).ToArray());
    }

    [TestMethod]
    public void Parse_EmptyBuildsArray_ReturnsNoPins()
    {
        Assert.IsEmpty(CurlPortClientPins.Parse("""{ "builds": [] }"""));
    }

    [TestMethod]
    public void Parse_MalformedJson_ThrowsNamingInvalidJson()
    {
        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse("{ not json"));

        StringAssert.Contains(exception.Message, "CurlPortBuilds.json is not valid JSON");
    }

    [TestMethod]
    [DataRow("""{ "release": "x" }""")]
    [DataRow("""{ "builds": {} }""")]
    [DataRow("""[]""")]
    public void Parse_NoBuildsArray_ThrowsNamingBuildsArray(string json)
    {
        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(json));

        StringAssert.Contains(exception.Message, "has no builds array");
    }

    [TestMethod]
    public void Parse_EntryIsNotAnObject_ThrowsNamingTheEntry()
    {
        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse("""{ "builds": [ "curl" ] }"""));

        StringAssert.Contains(exception.Message, "Entry 0 of builds");
        StringAssert.Contains(exception.Message, "is not an object");
    }

    [TestMethod]
    [DataRow("platform")]
    [DataRow("path")]
    [DataRow("sha256")]
    [DataRow("commit")]
    [DataRow("publishCommand")]
    [DataRow("published")]
    public void Parse_EntryMissingField_ThrowsNamingTheField(string field)
    {
        var fields = Fields();
        fields.Remove(field);

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(Builds(EntryOf(fields))));

        StringAssert.Contains(exception.Message, $"has no {field}");
    }

    [TestMethod]
    public void Parse_FieldIsBlank_ThrowsNamingTheField()
    {
        var fields = Fields();
        fields["commit"] = "  ";

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(Builds(EntryOf(fields))));

        StringAssert.Contains(exception.Message, "has no commit");
    }

    [TestMethod]
    public void Parse_FieldIsNotAString_ThrowsNamingTheField()
    {
        var json = Builds(Entry().Replace("\"published\": \"2026-11-04\"", "\"published\": 20261104", StringComparison.Ordinal));

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(json));

        StringAssert.Contains(exception.Message, "The published of entry 0");
        StringAssert.Contains(exception.Message, "is not a string");
    }

    [TestMethod]
    [DataRow("ABC")]
    [DataRow("ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ")]
    public void Parse_Sha256NotSixtyFourHexDigits_ThrowsNamingSha256(string sha256)
    {
        var fields = Fields();
        fields["sha256"] = sha256;

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(Builds(EntryOf(fields))));

        StringAssert.Contains(exception.Message, "The sha256 of entry 0");
    }

    [TestMethod]
    public void Parse_NullText_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CurlPortClientPins.Parse(null!));
    }

    [TestMethod]
    public void Parse_NoKind_IsACurl()
    {
        var pins = CurlPortClientPins.Parse(Builds(Entry()));

        Assert.AreEqual(CurlPortClientKind.Curl, pins[0].Kind);
    }

    [TestMethod]
    [DataRow("curl", CurlPortClientKind.Curl)]
    [DataRow("library", CurlPortClientKind.Library)]
    public void Parse_Kind_IsReadIntoKind(string kind, CurlPortClientKind expected)
    {
        var fields = Fields();
        fields["kind"] = kind;

        var pins = CurlPortClientPins.Parse(Builds(EntryOf(fields)));

        Assert.AreEqual(expected, pins[0].Kind);
    }

    [TestMethod]
    public void Parse_UnknownKind_ThrowsNamingIt()
    {
        var fields = Fields();
        fields["kind"] = "plugin";

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(Builds(EntryOf(fields))));

        StringAssert.Contains(exception.Message, "'plugin', not curl or library");
    }

    [TestMethod]
    public void Parse_KindIsNotAString_ThrowsNamingIt()
    {
        var json = Builds(Entry().Replace(" }", ", \"kind\": 1 }", StringComparison.Ordinal));

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(json));

        StringAssert.Contains(exception.Message, "The kind of entry 0");
    }

    [TestMethod]
    [TestCategory("Integration")]
    public void Parse_RepositoryPinFile_PinsTheLibraryAtTheCommitOfTheCurlOnWindows()
    {
        var path = Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), CurlPortClientPins.FileName);

        var pins = CurlPortClientPins.Parse(File.ReadAllText(path)).Where(pin => pin.Platform == "win-x64").ToList();

        var curl = pins.Single(pin => pin.Kind == CurlPortClientKind.Curl);
        var library = pins.Single(pin => pin.Kind == CurlPortClientKind.Library);
        Assert.AreEqual(curl.Commit, library.Commit);
        StringAssert.EndsWith(library.Path, "Libcurl.dll");
    }

    [TestMethod]
    [TestCategory("Integration")]
    public void Parse_RepositoryPinFile_ParsesWithoutFailure()
    {
        var path = Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), CurlPortClientPins.FileName);

        var pins = CurlPortClientPins.Parse(File.ReadAllText(path));

        Assert.IsNotNull(pins);
    }

    private static Dictionary<string, string> Fields() => new()
    {
        ["platform"] = "win-x64",
        ["path"] = "%LOCALAPPDATA%/Surl/curl-port/abc/curl.exe",
        ["sha256"] = Sha256,
        ["commit"] = "abc",
        ["publishCommand"] = "dotnet publish Curl.Console",
        ["published"] = "2026-11-04",
    };

    [TestMethod]
    public void Parse_CiHashStableAbsent_DefaultsToTrue()
    {
        Assert.IsTrue(CurlPortClientPins.Parse(Builds(Entry()))[0].CiHashStable);
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("false", false)]
    public void Parse_CiHashStableBoolean_ReadsTheFlag(string value, bool expected)
    {
        var json = Builds(Entry().Replace(" }", $", \"ciHashStable\": {value} }}", StringComparison.Ordinal));

        Assert.AreEqual(expected, CurlPortClientPins.Parse(json)[0].CiHashStable);
    }

    [TestMethod]
    public void Parse_CiHashStableString_ThrowsNamingTheEntry()
    {
        var json = Builds(Entry().Replace(" }", ", \"ciHashStable\": \"false\" }", StringComparison.Ordinal));

        var exception = Assert.ThrowsExactly<FormatException>(() => CurlPortClientPins.Parse(json));

        StringAssert.Contains(exception.Message, "ciHashStable of entry 0");
        StringAssert.Contains(exception.Message, "is not true or false");
    }

    private static string Entry(string platform = "win-x64")
    {
        var fields = Fields();
        fields["platform"] = platform;
        return EntryOf(fields);
    }

    private static string EntryOf(Dictionary<string, string> fields) =>
        "{ " + string.Join(", ", fields.Select(field => $"\"{field.Key}\": \"{field.Value}\"")) + " }";

    private static string Builds(params string[] entries) =>
        $$"""{ "builds": [ {{string.Join(", ", entries)}} ] }""";
}
