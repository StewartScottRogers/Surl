using System.Globalization;
using System.Text;

namespace Surl.Api;

/// <summary>
/// Spells the Oblivious HTTP members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own <c>--ohttp-*</c> options (ADR-0215
/// decision 7, BL-2682) and answers the key's start file from memory. No text built here holds the key or the seed: a refusal names
/// the property, never its value.
/// </summary>
internal static class ObliviousHttpArguments
{
    /// <summary>
    /// The path <c>--ohttp-key</c> is given when <see cref="SurlServerOptions.OhttpKey"/> holds the key's hex digits, and the only
    /// path <see cref="ReadStartFileWithKey"/> answers from memory.
    /// </summary>
    public const string KeyPath = "surl-api-ohttp-key.hex";

    /// <summary>Appends each <c>--ohttp-*</c> option the options' members differ from the default for.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        if (options.OhttpGatewayPath is { } gatewayPath)
        {
            arguments.AddRange(["--ohttp-gateway", gatewayPath]);
        }

        foreach (var relay in options.OhttpRelays)
        {
            arguments.AddRange(["--ohttp-relay", $"{relay.Path}={relay.GatewayUrl}"]);
        }

        if (options.OhttpKey is not null)
        {
            arguments.AddRange(["--ohttp-key", KeyPath]);
        }

        if (options.OhttpSeed is { } seed)
        {
            arguments.AddRange(["--ohttp-seed", seed.ToString(CultureInfo.InvariantCulture)]);
        }

        if (options.OhttpRelayInsecure)
        {
            arguments.Add("--ohttp-relay-insecure");
        }
    }

    /// <summary>
    /// Refuses an empty or white-space <see cref="SurlServerOptions.OhttpKey"/> and a null relay or a relay with a null path or gateway
    /// URL; <c>surl</c> judges every other value.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">The key is empty or white space, or a relay holds null.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        if (options.OhttpKey is { } key && string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("OhttpKey may not be empty.", nameof(options));
        }

        if (options.OhttpRelays.Any(relay => relay?.Path is null || relay.GatewayUrl is null))
        {
            throw new ArgumentException("OhttpRelays may not hold null or a relay with a null path or gateway URL.", nameof(options));
        }
    }

    /// <summary>
    /// Answers <see cref="KeyPath"/> with the options' key text and every other path through <paramref name="readFile"/> (the disk
    /// when it is null); without a key it returns <paramref name="readFile"/> untouched.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="readFile">The start-file reader so far, or null for the disk.</param>
    /// <returns>The reader a start reads its files through.</returns>
    public static Func<string, byte[]>? ReadStartFileWithKey(SurlServerOptions options, Func<string, byte[]>? readFile)
    {
        if (options.OhttpKey is not { } key)
        {
            return readFile;
        }

        var bytes = Encoding.ASCII.GetBytes(key);

        return path => string.Equals(path, KeyPath, StringComparison.Ordinal) ? bytes : (readFile ?? File.ReadAllBytes)(path);
    }
}
