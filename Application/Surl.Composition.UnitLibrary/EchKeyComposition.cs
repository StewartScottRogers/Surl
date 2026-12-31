using System.Security.Cryptography;
using Surl.Cli;
using Surl.Networking;
using Surl.Tls13;

namespace Surl.Composition;

/// <summary>
/// The ECH keys the server TLS settings serve (ADR-0240 decisions 1 to 4): those of every <c>--ech-key</c>
/// file, in the order given, or the one made for <c>--throwaway-ech-key</c>; the command line allows only
/// one of the two options. It also words the <c>ECHConfigList</c> a client is given.
/// </summary>
internal static class EchKeyComposition
{
    /// <summary>Reads the <c>--ech-key</c> files or makes the throwaway key; empty without either option.</summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="readFile">Reads a key file's bytes; <see langword="null"/> reads the disk.</param>
    /// <returns>The keys, most preferred first.</returns>
    /// <exception cref="TlsFileLoadException">A <c>--ech-key</c> file cannot serve (<see cref="TlsFileLoadFailure.EchKeyUnusable"/>).</exception>
    public static IReadOnlyList<EchServerKey> Compose(SurlCommandLine commandLine, Func<string, byte[]>? readFile)
    {
        if (commandLine.ThrowawayEchKeyPublicName is not { } publicName)
        {
            return [.. commandLine.EchKeyFiles.SelectMany(path => EchKeyFileLoader.Load(path, readFile))];
        }

        using var random = RandomNumberGenerator.Create();
        return [ThrowawayEchKey.Create(publicName, random)];
    }

    /// <summary>The <c>ECHConfigList</c> of <paramref name="keys"/> in base64, as <c>curl --ech ecl:</c> takes it.</summary>
    /// <param name="keys">The served keys.</param>
    /// <returns>The list, or <see langword="null"/> when no key is served.</returns>
    public static string? ConfigListBase64(IReadOnlyList<EchServerKey> keys) =>
        keys.Count == 0 ? null : Convert.ToBase64String(EchConfigList.Write(keys.Select(key => key.Config)));
}
