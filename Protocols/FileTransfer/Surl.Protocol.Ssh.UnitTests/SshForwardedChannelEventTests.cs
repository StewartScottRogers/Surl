using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ssh;

/// <summary>
/// What a <see cref="SshForwardedChannelEvent"/> says of itself: scheme <c>ssh</c>, command
/// <c>direct-tcpip</c>, its target, and the members a recorder or the control endpoint writes.
/// </summary>
[TestClass]
public sealed class SshForwardedChannelEventTests
{
    [TestMethod]
    public void WriteMembers_AClosedChannel_WritesEveryMemberIncludingWhoClosedIt()
    {
        var closed = new SshForwardedChannelEvent(3, "alice", "db.test:5432", SshForwardedChannelPhase.Closed)
        {
            Originator = "192.0.2.9:5555",
            BytesToOrigin = 12,
            BytesFromOrigin = 34,
            ClosedBy = SshForwardedChannelEnd.Origin,
        };
        var writer = new RecordingMemberWriter();

        closed.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new[]
            {
                "ExchangeId=3",
                "Scheme=ssh",
                "Account=alice",
                "Command=direct-tcpip",
                "Target=db.test:5432",
                "Originator=192.0.2.9:5555",
                "Phase=Closed",
                "ReasonCode=",
                "BytesToOrigin=12",
                "BytesFromOrigin=34",
                "ClosedBy=Origin",
            },
            writer.Members);
        Assert.AreEqual("ssh_forwarded_channel", closed.KindName);
        Assert.AreEqual("alice", closed.Account);
    }

    [TestMethod]
    public void WriteMembers_ARefusal_WritesItsReasonCodeAndNoCloser()
    {
        var refused = new SshForwardedChannelEvent(3, null, "10.9.9.9:80", SshForwardedChannelPhase.Refused) { ReasonCode = 1 };
        var writer = new RecordingMemberWriter();

        refused.WriteMembers(writer);

        CollectionAssert.Contains(writer.Members, "ReasonCode=1");
        Assert.IsFalse(writer.Members.Any(member => member.StartsWith("ClosedBy", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void WriteMembers_NullWriter_Throws()
    {
        var channelEvent = new SshForwardedChannelEvent(3, null, "x:1", SshForwardedChannelPhase.Opened);

        Assert.ThrowsExactly<ArgumentNullException>(() => channelEvent.WriteMembers(null!));
    }

    private sealed class RecordingMemberWriter : ISurlEventMemberWriter
    {
        public List<string> Members { get; } = [];

        public void Text(string name, string? value) => Members.Add($"{name}={value}");

        public void TextList(string name, IReadOnlyList<string>? values) => Members.Add($"{name}={string.Join(',', values ?? [])}");

        public void Number(string name, long? value) => Members.Add($"{name}={value}");

        public void Flag(string name, bool value) => Members.Add($"{name}={value}");

        public void Choice(string name, Enum value) => Members.Add($"{name}={value}");

        public void Name(string name, string value) => Members.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Members.Add($"{name}={value.Length}");
    }
}
