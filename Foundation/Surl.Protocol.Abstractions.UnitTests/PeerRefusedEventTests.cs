using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class PeerRefusedEventTests
{
    [TestMethod]
    public void WriteMembers_APeer_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var refused = new PeerRefusedEvent("hyperv://x/", "http", VmSocketPeer.ForVsock(3, 4), PeerRefusedEvent.WrongVirtualMachine);

        refused.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ListenUrl", "hyperv://x/"), ("Scheme", "http"), ("Client", "vsock:3:4"), ("Reason", "wrong-virtual-machine"),
            },
            writer.Members);
    }

    [TestMethod]
    public void WriteMembers_AnUnreadablePeer_WritesNoClient()
    {
        var writer = new RecordingSurlEventMemberWriter();

        new PeerRefusedEvent("hyperv://x/", "http", null, PeerRefusedEvent.PeerUnreadable).WriteMembers(writer);

        Assert.AreEqual(("Client", (string?)null), writer.Members[2]);
    }

    [TestMethod]
    public void Facts_APeerRefusal_HasASchemeAndNoExchangeOrAccount()
    {
        SurlEvent refused = new PeerRefusedEvent("hyperv://x/", "http", null, PeerRefusedEvent.PeerUnreadable);

        Assert.IsNull(refused.ExchangeId);
        Assert.AreEqual("http", refused.Scheme);
        Assert.IsNull(refused.Account);
        Assert.AreEqual("peer_refused", refused.KindName);
    }

    [TestMethod]
    public void Constants_AreTheReasonsTheAdrNames()
    {
        Assert.AreEqual("wrong-virtual-machine", PeerRefusedEvent.WrongVirtualMachine);
        Assert.AreEqual("peer-unreadable", PeerRefusedEvent.PeerUnreadable);
    }

    [TestMethod]
    public void Members_HoldNoPayloadOrCredential()
    {
        var names = typeof(PeerRefusedEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(property => property.Name)
            .ToArray();

        Assert.IsEmpty(names.Where(name => new[] { "Payload", "Login", "Password", "Credential", "Token", "Bytes" }.Any(word => name.Contains(word, StringComparison.Ordinal))));
    }

    [TestMethod]
    public void ReportRefusedPeersTo_ADefaultListener_DoesNothing()
    {
        IConnectionListener listener = new DefaultListener();

        listener.ReportRefusedPeersTo((_, _) => Assert.Fail("A listener that admits every peer reports none."));
    }

    private sealed class DefaultListener : IConnectionListener
    {
        public ListenUrl ListenUrl => throw new NotSupportedException();

        public IReadOnlyList<System.Net.EndPoint> BoundEndPoints => [];

        public ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
