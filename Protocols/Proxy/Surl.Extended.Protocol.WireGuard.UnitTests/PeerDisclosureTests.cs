using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// What a WireGuard client may learn (NFR-019, ADR-0207 layer 2; ADR-0219 decision 7): an initiation from an unknown client, one with a
/// wrong <c>mac1</c>, one that is not a message, and a replayed timestamp each get silence, and the answer to an accepted initiation holds
/// neither the peer's private key nor a planted value. A refusal never reaches the exchange log with a key in it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly byte[] PeerPrivateKey = WireGuardTestKit.Key(7);

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();

    private static bool HoldsASecret(byte[] bytes) =>
        PlantedPeerSecrets.ContainsAny(bytes) || bytes.AsSpan().IndexOf(PeerPrivateKey) >= 0;

    private (WireGuardProtocolServer Server, Surl.Cryptography.Noise.NoiseIkPsk2Initiator Client) ServerAndClient()
    {
        var clientPublicKey = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(3)).StaticPublicKey;
        var server = new WireGuardProtocolServer(PeerPrivateKey, [new WireGuardPeer(clientPublicKey)], new FixedWireGuardRandom(5, 6));

        return (server, WireGuardTestKit.Initiator(1, server.PublicKey));
    }

    [TestMethod]
    public async Task ServeAsync_UnknownClientBadMac1GarbageAndAReplay_SendsNothingAfterTheFirstAnswerAndLogsNoSecret()
    {
        var (server, client) = ServerAndClient();
        byte[] valid = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        byte[] stranger = WireGuardTestKit.Initiation(WireGuardTestKit.Initiator(2, server.PublicKey), WireGuardTestKit.Epoch, 2, server.PublicKey);
        byte[] wrongMac1 = [.. valid];
        wrongMac1[120] ^= 0xFF;
        byte[] garbage = Encoding.UTF8.GetBytes(PlantedPeerSecrets.UserName + PlantedPeerSecrets.ExceptionMessage);
        var flow = new ScriptedDatagramFlow(stranger, wrongMac1, garbage, valid, valid);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => server.ServeAsync(flow, WireGuardTestKit.Context(log, events)));

        Assert.HasCount(1, flow.Sent);
        Assert.IsFalse(HoldsASecret(flow.Sent.Single()), "An answer told the client a secret.");
        Assert.IsFalse(PlantedPeerSecrets.All.Any(planted => log.Notes.Any(note => note.Contains(planted, StringComparison.Ordinal))), "A dropped datagram's text reached the exchange log.");
    }

    [TestMethod]
    public async Task ServeAsync_AcceptedInitiation_AnswersWithoutThePeersPrivateKey()
    {
        var (server, client) = ServerAndClient();
        byte[] valid = WireGuardTestKit.Initiation(client, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var flow = new ScriptedDatagramFlow(valid);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => server.ServeAsync(flow, WireGuardTestKit.Context(log, events)));

        Assert.HasCount(1, flow.Sent);
        Assert.IsFalse(HoldsASecret(flow.Sent.Single()));
        Assert.IsFalse(events.Events.OfType<LoginJudgedEvent>().Any(judged => (judged.Account ?? string.Empty).Contains(Convert.ToBase64String(PeerPrivateKey), StringComparison.Ordinal)));
    }
}
