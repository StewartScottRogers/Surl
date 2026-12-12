using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>What <see cref="UnitTestMasque.StartAsync"/> started: the log and events the server wrote, its clock and its in-memory UDP seam.</summary>
/// <param name="Log">The exchange log.</param>
/// <param name="Events">The events published.</param>
/// <param name="Time">The server's clock.</param>
/// <param name="Origin">The in-memory outbound UDP seam.</param>
internal sealed record MasqueTestServer(RecordingExchangeLog Log, RecordingSurlEventPublisher Events, ManualTimeProvider Time, InMemoryUdpOriginConnector Origin)
{
    /// <summary>The tunnel events published, in order.</summary>
    public List<MasqueTunnelEvent> Tunnels => [.. Events.Events.OfType<MasqueTunnelEvent>()];
}
