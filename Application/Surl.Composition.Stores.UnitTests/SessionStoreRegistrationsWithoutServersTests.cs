using Surl.Core;

namespace Surl.Composition.Stores;

/// <summary>
/// The session store registrations of the MCP server and of the live-connection servers hold nothing when no such
/// server is composed (ADR-0167 decision 3, BL-2535), so an instance without them registers no sessions entry for them.
/// </summary>
[TestClass]
public sealed class SessionStoreRegistrationsWithoutServersTests
{
    [TestMethod]
    public void For_NoConnectionServer_IsNull() =>
        Assert.IsNull(ConnectionSessionStoreRegistration.For("signalr", isComposed: false, () => Task.CompletedTask, new SurlEventStream(TimeProvider.System)));

    [TestMethod]
    public void For_NoMcpServers_IsNull() =>
        Assert.IsNull(McpSessionStoreRegistration.For([], new SurlEventStream(TimeProvider.System)));
}
