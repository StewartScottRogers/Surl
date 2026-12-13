using System.Globalization;
using System.Text;

namespace Surl.Api;

/// <summary>
/// Spells the WireGuard members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own <c>--wireguard-*</c> options (ADR-0219
/// decision 7, BL-2714) and answers the key start files from memory. A key is text a test holds, never a file Surl.Api writes; no text
/// built here holds a key or the seed, and a refusal names the property, never a value.
/// </summary>
internal static class WireGuardArguments
{
    /// <summary>The path <c>--wireguard-private-key</c> is given when <see cref="SurlServerOptions.WireGuardPrivateKey"/> holds the key, and one of the paths <see cref="ReadStartFileWithKeys"/> answers from memory.</summary>
    public const string PrivateKeyPath = "surl-api-wireguard-private-key.txt";

    private const string PresharedKeyPathPrefix = "surl-api-wireguard-preshared-key-";

    /// <summary>Appends each <c>--wireguard-*</c> option the options' members differ from the default for.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        AddValue(arguments, options.WireGuardPrivateKey is null ? null : PrivateKeyPath, "--wireguard-private-key");
        for (var index = 0; index < options.WireGuardPeers.Count; index++)
        {
            var peer = options.WireGuardPeers[index];
            arguments.AddRange(["--wireguard-peer", peer.ClientAddress is null ? peer.PublicKey : $"{peer.PublicKey},{peer.ClientAddress}"]);
            AddValue(arguments, peer.PresharedKey is null ? null : $"{peer.PublicKey}={PresharedKeyPathOf(index)}", "--wireguard-preshared-key");
        }

        AddValue(arguments, options.WireGuardAddress, "--wireguard-address");
        AddValue(arguments, options.WireGuardMtu?.ToString(CultureInfo.InvariantCulture), "--wireguard-mtu");
        if (options.WireGuardAcceptAnyPeer)
        {
            arguments.Add("--wireguard-accept-any-peer");
        }

        AddValue(arguments, options.WireGuardSeed?.ToString(CultureInfo.InvariantCulture), "--wireguard-seed");
    }

    /// <summary>Refuses a null peer, a peer with no public key, and an empty or white-space private key, preshared key or tunnel address; <c>surl</c> judges every other value.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">A member holds null or an empty value.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        ThrowIfBlank(options.WireGuardPrivateKey, nameof(options.WireGuardPrivateKey));
        ThrowIfBlank(options.WireGuardAddress, nameof(options.WireGuardAddress));
        if (options.WireGuardPeers.Any(peer => peer?.PublicKey is null))
        {
            throw new ArgumentException("WireGuardPeers may not hold null or a peer with a null public key.", nameof(options));
        }

        if (options.WireGuardPeers.Any(peer => peer.PresharedKey is { } key && string.IsNullOrWhiteSpace(key)))
        {
            throw new ArgumentException("A WireGuardPeers PresharedKey may not be empty.", nameof(options));
        }
    }

    /// <summary>
    /// Answers <see cref="PrivateKeyPath"/> and each preshared key's path with the options' key text and every other path through
    /// <paramref name="readFile"/> (the disk when it is null); with no key it returns <paramref name="readFile"/> untouched.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="readFile">The start-file reader so far, or null for the disk.</param>
    /// <returns>The reader a start reads its files through.</returns>
    public static Func<string, byte[]>? ReadStartFileWithKeys(SurlServerOptions options, Func<string, byte[]>? readFile)
    {
        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (options.WireGuardPrivateKey is { } privateKey)
        {
            keys[PrivateKeyPath] = Encoding.ASCII.GetBytes(privateKey);
        }

        for (var index = 0; index < options.WireGuardPeers.Count; index++)
        {
            if (options.WireGuardPeers[index].PresharedKey is { } presharedKey)
            {
                keys[PresharedKeyPathOf(index)] = Encoding.ASCII.GetBytes(presharedKey);
            }
        }

        return keys.Count == 0 ? readFile : path => keys.TryGetValue(path, out var bytes) ? bytes : (readFile ?? File.ReadAllBytes)(path);
    }

    private static string PresharedKeyPathOf(int index) => $"{PresharedKeyPathPrefix}{index.ToString(CultureInfo.InvariantCulture)}.txt";

    private static void ThrowIfBlank(string? value, string name)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{name} may not be empty.", "options");
        }
    }

    private static void AddValue(List<string> arguments, string? value, string option)
    {
        if (value is not null)
        {
            arguments.AddRange([option, value]);
        }
    }
}
