using System.Security.Cryptography;
using Surl.Cli;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Composes the <c>--odoh-*</c> options (ADR-0222 decisions 2, 4, 6 and 7): the key file read before the lock, the target
/// (one key for the instance's life), the proxy over the outbound TLS seam, and the start warnings of the two loosening options.
/// </summary>
internal static class ObliviousDohComposition
{
    private const int PrivateKeySize = 32;

    private const int PrivateKeyHexLength = PrivateKeySize * 2;

    /// <summary>
    /// Reads the file <c>--odoh-key</c> names: one X25519 private key as 64 hexadecimal digits, with optional whitespace around it.
    /// A message names the file and never its content.
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="readFile">The start-file seam the other start files are read through.</param>
    /// <returns>The key, or <see langword="null"/> without the option; or the failure's exit code and message after <c>surl: </c>.</returns>
    internal static (byte[]? PrivateKey, SurlExitCode ExitCode, string? FailureMessage) ReadKey(SurlCommandLine commandLine, Func<string, byte[]> readFile)
    {
        if (commandLine.OdohKeyFile is not { } path)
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
            return (null, SurlExitCode.CouldNotReadFile, $"(37) Could not read Oblivious DoH key file {path}");
        }

        return TryReadHexKey(text, out var key)
            ? (key, SurlExitCode.Ok, null)
            : (null, SurlExitCode.CouldNotReadFile, $"(37) Oblivious DoH key file {path} must hold one private key as {PrivateKeyHexLength} hexadecimal digits");
    }

    /// <summary>Makes the target of <c>--odoh-target</c>, or <see langword="null"/> without it.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="privateKey">The key <see cref="ReadKey"/> read, or <see langword="null"/> to make one.</param>
    /// <returns>The target: the key from the file, else from the seed, else from the cryptographic source.</returns>
    internal static ObliviousDohTarget? ComposeTarget(SurlCommandLine commandLine, byte[]? privateKey)
    {
        if (!commandLine.OdohTarget)
        {
            return null;
        }

        IObliviousDohRandom random = commandLine.OdohSeed is { } seed ? new SeededObliviousDohRandom(seed) : new CryptographicObliviousDohRandom();

        return new ObliviousDohTarget(privateKey ?? random.NextBytes(ObliviousDohRandomKind.Key, PrivateKeySize), random);
    }

    /// <summary>Makes the proxy of <c>--odoh-proxy</c>, or <see langword="null"/> without it.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="connector">The outbound TLS seam, under the allowed-origin rule.</param>
    /// <param name="timeProvider">The clock the proxy's timeout is measured on.</param>
    /// <returns>The proxy.</returns>
    internal static ObliviousDohProxy? ComposeProxy(SurlCommandLine commandLine, IOriginTlsConnector connector, TimeProvider timeProvider) =>
        commandLine.OdohProxy ? new ObliviousDohProxy(connector, timeProvider, commandLine.OdohProxyInsecure) : null;

    /// <summary>Writes the two loosening warnings, from the info level up: <c>--odoh-seed</c> and <c>--odoh-proxy-insecure</c>.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarnings(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info)
        {
            return;
        }

        if (commandLine.OdohSeed is not null)
        {
            log.WriteLine("surl: warning: --odoh-seed makes the Oblivious DoH key and every response nonce predictable");
        }

        if (commandLine.OdohProxyInsecure)
        {
            log.WriteLine("surl: warning: --odoh-proxy-insecure lets the Oblivious DoH proxy trust any target certificate");
        }
    }

    private static bool TryReadHexKey(string text, out byte[] key)
    {
        key = [];
        if (text.Length != PrivateKeyHexLength || !text.All(Uri.IsHexDigit))
        {
            return false;
        }

        key = Convert.FromHexString(text);

        return true;
    }
}
