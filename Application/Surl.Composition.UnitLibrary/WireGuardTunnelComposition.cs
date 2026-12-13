using System.Net;
using System.Text;
using Surl.Cli;
using Surl.Extended.Protocol.WireGuard;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>The keys the WireGuard key files hold, read before the lock (ADR-0219 decision 3).</summary>
/// <param name="PrivateKey">The peer's private key from <c>--wireguard-private-key</c>, or <see langword="null"/> when it is to be generated.</param>
/// <param name="PresharedKeys">Each <c>--wireguard-preshared-key</c> key by the base64 public key of its client.</param>
internal sealed record WireGuardStartKeys(byte[]? PrivateKey, IReadOnlyDictionary<string, byte[]> PresharedKeys);

/// <summary>
/// The WireGuard peer and the user-space IP endpoint behind it as one instance holds them (ADR-0219 decisions 3, 5 and 8, BL-2713): the
/// keys and clients from the <c>--wireguard-*</c> options, the one <see cref="WireGuardTunnel"/> whose <see cref="TunnelListenerFactory"/>
/// serves every listen URL whose host is the tunnel address, and the TLS upgrader that tunnel is given.
/// </summary>
/// <param name="Tunnel">The peer, its endpoint and its listener factory.</param>
/// <param name="TlsUpgrader">Gets its settings once the server TLS is composed.</param>
/// <param name="IsKeyGenerated">Whether the peer's private key was made at start and not read from a file.</param>
public sealed record WireGuardTunnelComposition(WireGuardTunnel Tunnel, DeferredTlsStreamUpgrader TlsUpgrader, bool IsKeyGenerated)
{
    /// <summary>The start-up warning of <c>--wireguard-seed</c>, a constant.</summary>
    internal const string SeedWarning = "surl: warning: --wireguard-seed makes the WireGuard peer's keys guessable";

    /// <summary>The start-up warning of <c>--wireguard-accept-any-peer</c>, a constant.</summary>
    internal const string AcceptAnyPeerWarning = "surl: warning: --wireguard-accept-any-peer lets any client open a tunnel";

    private const int KeyByteCount = WireGuardPeer.KeyLength;
    private const int KeyTextLength = 44;
    private const int DefaultMtu = 1420;

    private static readonly IPAddress DefaultAddress = IPAddress.Parse("10.77.0.1");

    /// <summary>
    /// Reads the files <c>--wireguard-private-key</c> and each <c>--wireguard-preshared-key</c> name, each holding one key as 44 base64
    /// characters. A message names the option and never the file or its content.
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="readFile">The start-file seam the other start files are read through.</param>
    /// <returns>The keys, or <see langword="null"/> when no <c>wireguard</c> option was given; or the failure's exit code and message after <c>surl: </c>.</returns>
    internal static (WireGuardStartKeys? Keys, SurlExitCode ExitCode, string? FailureMessage) ReadKeys(SurlCommandLine commandLine, Func<string, byte[]> readFile)
    {
        byte[]? privateKey = null;
        if (commandLine.WireGuardPrivateKeyFile is { } path)
        {
            var (key, exitCode, failure) = ReadKeyFile("--wireguard-private-key", path, readFile);
            if (failure is not null)
            {
                return (null, exitCode, failure);
            }

            privateKey = key;
        }

        Dictionary<string, byte[]> presharedKeys = [];
        foreach (var preshared in commandLine.WireGuardPresharedKeys)
        {
            var (key, exitCode, failure) = ReadKeyFile("--wireguard-preshared-key", preshared.File, readFile);
            if (failure is not null)
            {
                return (null, exitCode, failure);
            }

            presharedKeys[preshared.PublicKey] = key!;
        }

        return (new WireGuardStartKeys(privateKey, presharedKeys), SurlExitCode.Ok, null);
    }

    /// <summary>
    /// Builds the peer for an instance that serves a <c>wireguard</c> listen URL: the clients from <c>--wireguard-peer</c> with their
    /// preshared keys, the tunnel address (default <c>10.77.0.1</c>) and MTU (default 1420), and the random source (cryptographic, or seeded by
    /// <c>--wireguard-seed</c>); a private key not read from a file is drawn from the source's static stream.
    /// </summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="keys">What <see cref="ReadKeys"/> read.</param>
    /// <param name="timeProvider">The clock of the tunnel's timers.</param>
    /// <param name="identifiers">Where the tunnel's TCP initial sequence numbers come from.</param>
    /// <returns>The peer, or <see langword="null"/> when no <c>wireguard</c> listen URL is served.</returns>
    internal static WireGuardTunnelComposition? Compose(SurlCommandLine commandLine, WireGuardStartKeys? keys, TimeProvider timeProvider, IIdentifierRandom identifiers)
    {
        if (!ServesWireGuard(commandLine))
        {
            return null;
        }

        IWireGuardRandom random = commandLine.WireGuardSeed is { } seed ? new SeededWireGuardRandom(seed) : new CryptographicWireGuardRandom();
        var privateKey = keys?.PrivateKey ?? DrawPrivateKey(random);
        var presharedKeys = keys?.PresharedKeys ?? new Dictionary<string, byte[]>();
        var clients = commandLine.WireGuardPeers.Select(peer => new WireGuardPeer(
            Convert.FromBase64String(peer.PublicKey), presharedKeys.GetValueOrDefault(peer.PublicKey), peer.ClientAddress));
        var upgrader = new DeferredTlsStreamUpgrader();
        var tunnel = new WireGuardTunnel(
            privateKey, clients, random, commandLine.WireGuardAddress ?? DefaultAddress, timeProvider, identifiers, commandLine.WireGuardMtu ?? DefaultMtu, upgrader,
            commandLine.WireGuardAcceptAnyPeer);

        return new WireGuardTunnelComposition(tunnel, upgrader, keys?.PrivateKey is null);
    }

    /// <summary>The status line that tells a test the key to hand its client, <c>wireguard public key: &lt;base64&gt;</c>, when the key was made at start; none when it was read from a file.</summary>
    /// <returns>The line, or <see langword="null"/>.</returns>
    internal string? FormatPublicKeyLine() =>
        IsKeyGenerated ? "wireguard public key: " + Convert.ToBase64String(Tunnel.Server.PublicKey) : null;

    /// <summary>Writes the warnings of <c>--wireguard-seed</c> and <c>--wireguard-accept-any-peer</c>, from the info level up, when a <c>wireguard</c> listen URL is served.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || !ServesWireGuard(commandLine))
        {
            return;
        }

        if (commandLine.WireGuardSeed is not null)
        {
            log.WriteLine(SeedWarning);
        }

        if (commandLine.WireGuardAcceptAnyPeer)
        {
            log.WriteLine(AcceptAnyPeerWarning);
        }
    }

    private static bool ServesWireGuard(SurlCommandLine commandLine) =>
        commandLine.ListenUrls.Any(listenUrl => listenUrl.Scheme == WireGuardProtocolServer.Scheme);

    private static byte[] DrawPrivateKey(IWireGuardRandom random)
    {
        var key = new byte[KeyByteCount];
        random.Fill(WireGuardRandomLabel.Static, key);

        return key;
    }

    private static (byte[]? Key, SurlExitCode ExitCode, string? Failure) ReadKeyFile(string option, string path, Func<string, byte[]> readFile)
    {
        string text;
        try
        {
            text = Encoding.ASCII.GetString(readFile(path)).Trim();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (null, SurlExitCode.CouldNotReadFile, $"(37) {option}: could not read the key file");
        }

        var key = new byte[KeyByteCount];
        return text.Length == KeyTextLength && Convert.TryFromBase64String(text, key, out var written) && written == KeyByteCount
            ? (key, SurlExitCode.Ok, null)
            : (null, SurlExitCode.FailedInit, $"(2) {option}: the key file must hold one key, 32 bytes of base64 (44 characters)");
    }
}
