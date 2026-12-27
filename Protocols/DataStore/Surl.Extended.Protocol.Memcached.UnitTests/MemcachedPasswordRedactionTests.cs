using System.Buffers;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>No password, nor its length, reaches the log or the event stream (ADR-0234 decision 6).</summary>
[TestClass]
public sealed class MemcachedPasswordRedactionTests
{
    private const string Login = "set auth 0 0 12\r\nalice s3cret\r\n";
    private const string MaskedLogin = "set auth 0 0 ****\r\n****\r\n";

    public TestContext TestContext { get; set; } = null!;

    private static IReceivedBytesRedactor Redactor(bool needsLogin) =>
        new MemcachedTestServer(anonymous: !needsLogin).Server.CreateRedactor(new ExchangeRedactionContext(1, "memcached"));

    private static string Logged(IReceivedBytesRedactor redactor, params string[] chunks)
    {
        var output = new ArrayBufferWriter<byte>();

        foreach (var chunk in chunks)
        {
            redactor.Redact(Encoding.ASCII.GetBytes(chunk), output);
        }

        redactor.Flush(output);
        return Encoding.ASCII.GetString(output.WrittenSpan);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Login_SplitAnywhere_IsMasked(bool needsLogin)
    {
        for (var split = 0; split <= Login.Length; split++)
        {
            var logged = Logged(Redactor(needsLogin), Login[..split], Login[split..]);

            Assert.AreEqual(MaskedLogin, logged, $"split at {split}");
        }

        Assert.AreEqual(MaskedLogin, Logged(Redactor(needsLogin), [.. Login.Select(c => c.ToString())]));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Login_CutOffByTheConnectionEnding_ShowsNoPartOfThePassword(bool needsLogin)
    {
        for (var length = 0; length < Login.Length; length++)
        {
            var logged = Logged(Redactor(needsLogin), Login[..length]);

            Assert.DoesNotContain("s3", logged, $"cut at {length}");
            Assert.DoesNotContain("12", logged, $"cut at {length}");
        }
    }

    [TestMethod]
    [DataRow(true, "set auth 0 0 5\r\nalice s3cret\r\n", "set auth 0 0 ****\r\n****\r\n****\r\n")]
    [DataRow(false, "set auth 0 0 5\r\nalice s3cret\r\n", "set auth 0 0 ****\r\n****\r\n****\r\n")]
    [DataRow(false, "set auth x 0 12\r\nalice s3cret\r\n", "set auth x 0 ****\r\n****\r\n")]
    [DataRow(true, "set auth 0 0 x\r\nalice s3cret\r\n", "set auth 0 0 ****\r\n****\r\n")]
    [DataRow(true, "set auth 0 0\r\nalice s3cret\r\n", "set auth 0 0\r\n****\r\n")]
    [DataRow(true, "set  x 0 0 12 noreply\nalice s3cret\r\n", "set  x 0 0 **** noreply\n****\r\n")]
    [DataRow(true, "set auth 0 0 16385\r\nalice s3cret\r\n", "set auth 0 0 ****\r\n****")]
    public void MisframedLogin_ShowsNoPartOfThePassword(bool needsLogin, string sent, string expected)
    {
        Assert.AreEqual(expected, Logged(Redactor(needsLogin), sent));
    }

    [TestMethod]
    public void BeforeTheLogin_ALineThatIsNoCommandIsMaskedWhole()
    {
        var logged = Logged(Redactor(needsLogin: true), "alice s3cret\r\nversion\r\n\r\nadd k 0 0 1\r\nx\r\n");

        Assert.AreEqual("****\r\nversion\r\n****\r\nadd k 0 0 1\r\n****\r\n", logged);
    }

    [TestMethod]
    public void OnceStoredIsSent_OtherSetsAreLoggedAsSent()
    {
        var redactor = Redactor(needsLogin: true);
        var output = new ArrayBufferWriter<byte>();
        redactor.Redact(Encoding.ASCII.GetBytes(Login), output);
        redactor.ObserveSent("CLIENT_ERROR unauthenticated\r\n"u8);
        redactor.ObserveSent("STORED\r\n"u8);

        redactor.Redact("set k 0 0 5\r\nhello\r\nget k\r\nnonsense\r\nset k x 0 1\r\n"u8, output);

        Assert.AreEqual(
            MaskedLogin + "set k 0 0 5\r\nhello\r\nget k\r\nnonsense\r\nset k x 0 1\r\n",
            Encoding.ASCII.GetString(output.WrittenSpan));
    }

    [TestMethod]
    public void ALineLongerThanAnyServed_HidesEverythingFromThereOn()
    {
        var logged = Logged(Redactor(needsLogin: false), "version\r\n", new string('x', 1048577), "\r\n" + Login);

        Assert.AreEqual("version\r\n****", logged);
    }

    [TestMethod]
    public async Task Logins_LeaveNoPasswordInANoteOrAnEvent()
    {
        var server = new MemcachedTestServer(anonymous: false)
        {
            Faults = new ScriptedFaultPlan(new FaultRule("o", FaultKind.OutOfSpace) { Stage = FaultStage.StoreWrite }),
        };

        await server.SendAsync(
            "set auth 0 0 11\r\nalice wr0ng\r\n" + Login + "set k 0 0 1\r\nx\r\n" + Login, TestContext.CancellationToken);

        var published = string.Join('\n', server.Log.Notes.Concat(server.Events.Events.Select(e => e.ToString()!)));
        Assert.DoesNotContain("s3cret", published);
        Assert.DoesNotContain("wr0ng", published);
    }
}
