using Surl.Cli;
using Surl.ObliviousHttp;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Composes the <c>--ohttp-*</c> options (ADR-0215 decisions 2, 3, 4, 7 and 8 and amendment 2): the key file read before the lock, the gateway
/// (one key for the instance's life), the relays over the origin connectors, and the start warnings of the two loosening options.
/// Nothing is made without an option, so every answer is as it was. Nothing here is static state.
/// </summary>
internal static class ObliviousHttpComposition
{
    private const byte GatewayKeyId = 1;

    private const int PrivateKeyHexLength = 64;

    /// <summary>The start-up warning of <c>--ohttp-seed</c>, a constant.</summary>
    internal const string SeedWarning = "surl: warning: --ohttp-seed makes the Oblivious HTTP gateway key and every response nonce predictable";

    /// <summary>The start-up warning of <c>--ohttp-relay-insecure</c>, a constant.</summary>
    internal const string RelayInsecureWarning = "surl: warning: --ohttp-relay-insecure lets the Oblivious HTTP relay trust any gateway certificate";

    /// <summary>
    /// Reads the file <c>--ohttp-key</c> names: one X25519 private key as 64 hexadecimal digits, with optional whitespace around it.
    /// A message names the file and never its content.
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="readFile">The start-file seam the other start files are read through.</param>
    /// <returns>The key, or <see langword="null"/> without the option; or the failure's exit code and message after <c>surl: </c>.</returns>
    internal static (byte[]? PrivateKey, SurlExitCode ExitCode, string? FailureMessage) ReadKey(SurlCommandLine commandLine, Func<string, byte[]> readFile)
    {
        if (commandLine.OhttpKeyFile is not { } path)
        {
            return (null, SurlExitCode.Ok, null);
        }

        string text;
        try
        {
            text = System.Text.Encoding.ASCII.GetString(readFile(path)).Trim();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (null, SurlExitCode.CouldNotReadFile, $"(37) Could not read Oblivious HTTP key file {path}");
        }

        return text.Length == PrivateKeyHexLength && text.All(Uri.IsHexDigit)
            ? (Convert.FromHexString(text), SurlExitCode.Ok, null)
            : (null, SurlExitCode.CouldNotReadFile, $"(37) Oblivious HTTP key file {path} must hold one private key as {PrivateKeyHexLength} hexadecimal digits");
    }

    /// <summary>Makes the gateway of <c>--ohttp-gateway</c>, or <see langword="null"/> without it.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="privateKey">The key <see cref="ReadKey"/> read, or <see langword="null"/> to make one.</param>
    /// <returns>The gateway: the key from the file, else from the seed, else from the cryptographic source.</returns>
    internal static ObliviousGatewayEndpoint? ComposeGateway(SurlCommandLine commandLine, byte[]? privateKey)
    {
        if (commandLine.OhttpGatewayPath is not { } path)
        {
            return null;
        }

        IOhttpRandom random = commandLine.OhttpSeed is { } seed ? new SeededOhttpRandom(seed) : new CryptographicOhttpRandom();
        var key = privateKey is null ? OhttpGatewayKey.Create(GatewayKeyId, random) : new OhttpGatewayKey(GatewayKeyId, privateKey);

        return new ObliviousGatewayEndpoint(key, random, path);
    }

    /// <summary>Makes each relay of <c>--ohttp-relay</c>; an <c>https</c> gateway is reached through the outbound TLS seam, checking its certificate unless <c>--ohttp-relay-insecure</c> was given.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="connector">The plain origin connector, under the allowed-origin rule.</param>
    /// <param name="tlsConnector">The outbound TLS seam, under the same rule.</param>
    /// <returns>The relays in command-line order; <see langword="null"/> without any.</returns>
    internal static IReadOnlyList<ObliviousRelayEndpoint>? ComposeRelays(SurlCommandLine commandLine, IOriginConnector connector, IOriginTlsConnector tlsConnector) =>
        commandLine.OhttpRelays.Count == 0
            ? null
            : [.. commandLine.OhttpRelays.Select(relay => relay.GatewayIsSecure
                ? new ObliviousRelayEndpoint(relay.RelayPath, relay.GatewayHost, relay.GatewayPort, relay.GatewayPath, tlsConnector, !commandLine.OhttpRelayInsecure)
                : new ObliviousRelayEndpoint(relay.RelayPath, relay.GatewayHost, relay.GatewayPort, relay.GatewayPath, connector))];

    /// <summary>Writes the two loosening warnings, from the info level up: <c>--ohttp-seed</c> and <c>--ohttp-relay-insecure</c>.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarnings(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info)
        {
            return;
        }

        if (commandLine.OhttpSeed is not null)
        {
            log.WriteLine(SeedWarning);
        }

        if (commandLine.OhttpRelayInsecure)
        {
            log.WriteLine(RelayInsecureWarning);
        }
    }
}
