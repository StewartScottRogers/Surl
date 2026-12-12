using System.Globalization;
using System.Text;

namespace Surl.Api;

/// <summary>
/// Spells the Oblivious DoH members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own <c>--odoh-*</c> options (ADR-0222
/// decision 6, BL-2735) and answers the key's start file from memory. No text built here holds the key or the seed: a refusal
/// names the property, never its value.
/// </summary>
internal static class ObliviousDohArguments
{
    /// <summary>
    /// The path <c>--odoh-key</c> is given when <see cref="SurlServerOptions.OdohKey"/> holds the key's hex digits, and the only
    /// path <see cref="ReadStartFileWithKey"/> answers from memory.
    /// </summary>
    public const string KeyPath = "surl-api-odoh-key.hex";

    /// <summary>Appends each <c>--odoh-*</c> option the options' members differ from the default for.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        AddFlag(arguments, options.OdohTarget, "--odoh-target");
        AddFlag(arguments, options.OdohProxy, "--odoh-proxy");
        if (options.OdohKey is not null)
        {
            arguments.AddRange(["--odoh-key", KeyPath]);
        }

        if (options.OdohSeed is { } seed)
        {
            arguments.AddRange(["--odoh-seed", seed.ToString(CultureInfo.InvariantCulture)]);
        }

        AddFlag(arguments, options.OdohProxyInsecure, "--odoh-proxy-insecure");
    }

    /// <summary>Refuses an empty or white-space <see cref="SurlServerOptions.OdohKey"/>; <c>surl</c> judges every other value.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">The key is empty or white space.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        if (options.OdohKey is { } key && string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("OdohKey may not be empty.", nameof(options));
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
        if (options.OdohKey is not { } key)
        {
            return readFile;
        }

        var bytes = Encoding.ASCII.GetBytes(key);

        return path => string.Equals(path, KeyPath, StringComparison.Ordinal) ? bytes : (readFile ?? File.ReadAllBytes)(path);
    }

    private static void AddFlag(List<string> arguments, bool isOn, string option)
    {
        if (isOn)
        {
            arguments.Add(option);
        }
    }
}
