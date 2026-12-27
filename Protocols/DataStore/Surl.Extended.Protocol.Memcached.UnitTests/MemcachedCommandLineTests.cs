using System.Text;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// <see cref="MemcachedCommandLine"/> on ADR-0234 decision 2's word counts, numbers and <c>noreply</c>.
/// </summary>
[TestClass]
public sealed class MemcachedCommandLineTests
{
    private const string BadLine = "CLIENT_ERROR bad command line format";
    private const string BadExptime = "CLIENT_ERROR invalid exptime argument";
    private const string BadDelta = "CLIENT_ERROR invalid numeric delta argument";
    private const string DeleteUsage = "CLIENT_ERROR bad command line format.  Usage: delete <key> [noreply]";

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("mg greeting v")]
    [DataRow("Get greeting")]
    [DataRow("get")]
    [DataRow("gat")]
    [DataRow("set k 0 0")]
    [DataRow("set k 0 0 1 noreply extra")]
    [DataRow("cas k 0 0 1")]
    [DataRow("cas k 0 0 1 1 noreply extra")]
    [DataRow("incr k")]
    [DataRow("decr k 1 noreply extra")]
    [DataRow("touch k")]
    [DataRow("delete")]
    [DataRow("delete k 0 noreply extra")]
    [DataRow("flush_all 1 noreply extra")]
    [DataRow("verbosity")]
    [DataRow("verbosity 1 noreply extra")]
    [DataRow("HTTP/1.1 get")]
    public void Read_UnknownNameOrWrongWordCount_IsError(string line)
    {
        var outcome = Read(line);

        Assert.AreEqual("ERROR", outcome.RefusalLine);
        Assert.IsFalse(outcome.NoReply);
        Assert.IsFalse(outcome.ClosesConnection);
    }

    [TestMethod]
    [DataRow("GET / HTTP/1.1")]
    [DataRow("POST /x HTTP/1.0")]
    [DataRow("HTTP/1.1")]
    public void Read_HttpRequestLine_ClosesWithNoReply(string line)
    {
        var outcome = Read(line);

        Assert.IsTrue(outcome.ClosesConnection);
        Assert.IsNull(outcome.RefusalLine);
        Assert.IsNull(outcome.Command);
    }

    [TestMethod]
    public void Read_KnownNameEndingInHttpVersion_IsAnOrdinaryCommand()
    {
        var command = Command("get HTTP/1.1");

        Assert.AreEqual(MemcachedVerb.Get, command.Verb);
        Assert.IsFalse(Read("get HTTP/1.1").ClosesConnection);
    }

    [TestMethod]
    [DataRow("set k x 0 1", BadLine)]
    [DataRow("set k -1 0 1", BadLine)]
    [DataRow("set k 18446744073709551616 0 1", BadLine)]
    [DataRow("set k 0 9223372036854775808 1", BadLine)]
    [DataRow("set k 0 -9223372036854775809 1", BadLine)]
    [DataRow("set k 0 - 1", BadLine)]
    [DataRow("set k 0 0 -1", BadLine)]
    [DataRow("set k 0 0 2147483646", BadLine)]
    [DataRow("set k 0 0 1x", BadLine)]
    [DataRow("set k + 0 1", BadLine)]
    [DataRow("cas k 0 0 1 18446744073709551616", BadLine)]
    [DataRow("cas k x 0 1 1", BadLine)]
    [DataRow("incr k -1", BadDelta)]
    [DataRow("decr k 1.5", BadDelta)]
    [DataRow("touch k soon", BadExptime)]
    [DataRow("gat soon k", BadExptime)]
    [DataRow("gats soon", BadExptime)]
    [DataRow("flush_all soon", BadExptime)]
    [DataRow("verbosity loud", BadLine)]
    [DataRow("delete k 1", DeleteUsage)]
    [DataRow("delete k 0 extra", DeleteUsage)]
    [DataRow("delete k 1 noreply", DeleteUsage, true)]
    [DataRow("touch k noreply", BadExptime, true)]
    [DataRow("set k 0 0 noreply", BadLine, true)]
    [DataRow("verbosity noreply", BadLine, true)]
    public void Read_BadArgument_IsRefusedWithItsLine(string line, string refusal, bool noReply = false)
    {
        var outcome = Read(line);

        Assert.AreEqual(refusal, outcome.RefusalLine);
        Assert.AreEqual(noReply, outcome.NoReply);
        Assert.IsNull(outcome.Command);
    }

    [TestMethod]
    [DataRow("get a {0}")]
    [DataRow("gets {0}")]
    [DataRow("gat 0 {0}")]
    [DataRow("set {0} 0 0 1")]
    [DataRow("cas {0} 0 0 1 1")]
    [DataRow("incr {0} 1")]
    [DataRow("touch {0} 1")]
    [DataRow("delete {0}")]
    public void Read_KeyOf251Bytes_IsABadCommandLine(string format)
    {
        var outcome = Read(string.Format(format, new string('k', 251)));

        Assert.AreEqual(BadLine, outcome.RefusalLine);
    }

    [TestMethod]
    public void Read_KeyOf250BytesHoldingATabAndANulByte_IsAccepted()
    {
        var key = "a\tb\0" + new string('k', 246);

        var command = Command("get " + key);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(key), command.Keys[0]);
    }

    [TestMethod]
    public void Read_RunsOfSpacesAndLeadingSpaces_SplitAsOne()
    {
        var command = Command("  get   a  b  a ");

        CollectionAssert.AreEqual(new[] { "a", "b", "a" }, Keys(command));
    }

    [TestMethod]
    [DataRow("set k +4294967295 -2147483648 +2147483645", MemcachedVerb.Set)]
    [DataRow("add k 4294967295 -2147483648 2147483645", MemcachedVerb.Add)]
    [DataRow("replace k 4294967295 -2147483648 2147483645 anything", MemcachedVerb.Replace)]
    [DataRow("prepend k 4294967295 -2147483648 2147483645", MemcachedVerb.Prepend)]
    public void Read_StorageLine_ReadsItsNumbers(string line, MemcachedVerb verb)
    {
        var command = Command(line);

        Assert.AreEqual(verb, command.Verb);
        Assert.AreEqual(uint.MaxValue, command.Flags);
        Assert.AreEqual(int.MinValue, command.ExpTime);
        Assert.AreEqual(2147483645, command.ByteCount);
        Assert.IsTrue(command.TakesDataBlock);
        Assert.IsFalse(command.NoReply);
    }

    [TestMethod]
    public void Read_CasLine_ReadsItsUniqueNumberAndNoReply()
    {
        var command = Command("cas k 1 2 3 18446744073709551615 noreply");

        Assert.AreEqual(MemcachedVerb.Cas, command.Verb);
        Assert.AreEqual(ulong.MaxValue, command.Unique);
        Assert.IsTrue(command.NoReply);
        Assert.IsTrue(command.TakesDataBlock);
    }

    [TestMethod]
    [DataRow("incr k 18446744073709551615", MemcachedVerb.Incr, false)]
    [DataRow("decr k 18446744073709551615 noreply", MemcachedVerb.Decr, true)]
    public void Read_ArithmeticLine_ReadsItsDelta(string line, MemcachedVerb verb, bool noReply)
    {
        var command = Command(line);

        Assert.AreEqual(verb, command.Verb);
        Assert.AreEqual(ulong.MaxValue, command.Delta);
        Assert.AreEqual(noReply, command.NoReply);
        Assert.IsFalse(command.TakesDataBlock);
    }

    [TestMethod]
    [DataRow("touch k -1", MemcachedVerb.Touch, -1, 1)]
    [DataRow("gat -1 a b", MemcachedVerb.Gat, -1, 2)]
    [DataRow("gats 60", MemcachedVerb.Gats, 60, 0)]
    [DataRow("gets a b", MemcachedVerb.Gets, 0, 2)]
    [DataRow("flush_all", MemcachedVerb.FlushAll, 0, 0)]
    [DataRow("flush_all 30", MemcachedVerb.FlushAll, 30, 0)]
    [DataRow("flush_all noreply", MemcachedVerb.FlushAll, 0, 0)]
    [DataRow("flush_all -5 ignored", MemcachedVerb.FlushAll, -5, 0)]
    [DataRow("delete k 0", MemcachedVerb.Delete, 0, 1)]
    [DataRow("delete k noreply", MemcachedVerb.Delete, 0, 1)]
    [DataRow("delete k 0 noreply", MemcachedVerb.Delete, 0, 1)]
    [DataRow("version now please", MemcachedVerb.Version, 0, 0)]
    [DataRow("quit noreply", MemcachedVerb.Quit, 0, 0)]
    [DataRow("verbosity 2", MemcachedVerb.Verbosity, 0, 0)]
    public void Read_OtherCommand_GivesItsVerbExptimeAndKeys(string line, MemcachedVerb verb, int exptime, int keys)
    {
        var command = Command(line);

        Assert.AreEqual(verb, command.Verb);
        Assert.AreEqual(exptime, command.ExpTime);
        Assert.HasCount(keys, command.Keys);
    }

    [TestMethod]
    [DataRow("version noreply")]
    [DataRow("quit noreply")]
    [DataRow("get noreply")]
    public void Read_CommandWithoutNoReply_DoesNotTakeIt(string line) =>
        Assert.IsFalse(Command(line).NoReply);

    [TestMethod]
    public void Read_StatsWithArguments_KeepsThem()
    {
        var command = Command("stats items now");

        CollectionAssert.AreEqual(new[] { "items", "now" }, command.Arguments.Select(Encoding.UTF8.GetString).ToArray());
    }

    private static MemcachedCommandLineOutcome Read(string line) =>
        MemcachedCommandLine.Read(Encoding.UTF8.GetBytes(line));

    private static MemcachedCommand Command(string line)
    {
        var command = Read(line).Command;
        Assert.IsNotNull(command);
        return command;
    }

    private static string[] Keys(MemcachedCommand command) =>
        command.Keys.Select(Encoding.UTF8.GetString).ToArray();
}
