using System.Globalization;
using System.Text;

namespace Surl.Api;

/// <summary>
/// Spells the Privacy Pass members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own <c>--privacy-pass-*</c> and
/// <c>--require-private-token</c> options (ADR-0224 decision 7, BL-2751) and answers the two key start files from memory. A key is
/// text a test holds, never a file Surl.Api writes; no text built here holds a key or the seed, and a refusal names the property or
/// the in-memory file's name, never a value.
/// </summary>
internal static class PrivacyPassArguments
{
    /// <summary>The path <c>--privacy-pass-key</c> is given when <see cref="SurlServerOptions.PrivacyPassKey"/> holds the key, and one of the two paths <see cref="ReadStartFileWithKeys"/> answers from memory.</summary>
    public const string KeyPath = "surl-api-privacy-pass-key.pem";

    /// <summary>The path <c>--privacy-pass-token-key</c> is given when <see cref="SurlServerOptions.PrivacyPassTokenKey"/> holds the key, and the other path <see cref="ReadStartFileWithKeys"/> answers from memory.</summary>
    public const string TokenKeyPath = "surl-api-privacy-pass-token-key.pem";

    /// <summary>The path <c>--privacy-pass-voprf-key</c> is given when <see cref="SurlServerOptions.PrivacyPassVoprfKey"/> holds the key, and the third path <see cref="ReadStartFileWithKeys"/> answers from memory.</summary>
    public const string VoprfKeyPath = "surl-api-privacy-pass-voprf-key.txt";

    /// <summary>Appends each Privacy Pass option the options' members differ from the default for.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        if (options.PrivacyPassIssuer)
        {
            arguments.Add("--privacy-pass-issuer");
        }

        AddValue(arguments, options.PrivacyPassIssuerPath, "--privacy-pass-issuer-path");
        AddValue(arguments, options.PrivacyPassIssuerName, "--privacy-pass-issuer-name");
        AddValue(arguments, options.PrivacyPassKey is null ? null : KeyPath, "--privacy-pass-key");
        AddValue(arguments, options.PrivacyPassTokenKey is null ? null : TokenKeyPath, "--privacy-pass-token-key");
        AddValue(arguments, options.PrivacyPassVoprfKey is null ? null : VoprfKeyPath, "--privacy-pass-voprf-key");
        AddValue(arguments, options.PrivacyPassSeed?.ToString(CultureInfo.InvariantCulture), "--privacy-pass-seed");
        foreach (var type in options.PrivacyPassTypes)
        {
            arguments.AddRange(["--privacy-pass-type", type.ToString(CultureInfo.InvariantCulture)]);
        }
        foreach (var path in options.RequirePrivateTokenPaths)
        {
            arguments.AddRange(["--require-private-token", path]);
        }
    }

    /// <summary>Refuses an empty or white-space <see cref="SurlServerOptions.PrivacyPassKey"/> or <see cref="SurlServerOptions.PrivacyPassTokenKey"/>; <c>surl</c> judges every other value.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">A key is empty or white space.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        ThrowIfBlank(options.PrivacyPassKey, nameof(options.PrivacyPassKey));
        ThrowIfBlank(options.PrivacyPassTokenKey, nameof(options.PrivacyPassTokenKey));
        ThrowIfBlank(options.PrivacyPassVoprfKey, nameof(options.PrivacyPassVoprfKey));
    }

    /// <summary>
    /// Answers <see cref="KeyPath"/> and <see cref="TokenKeyPath"/> with the options' key text and every other path through
    /// <paramref name="readFile"/> (the disk when it is null); with neither key it returns <paramref name="readFile"/> untouched.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="readFile">The start-file reader so far, or null for the disk.</param>
    /// <returns>The reader a start reads its files through.</returns>
    public static Func<string, byte[]>? ReadStartFileWithKeys(SurlServerOptions options, Func<string, byte[]>? readFile)
    {
        if (options.PrivacyPassKey is null && options.PrivacyPassTokenKey is null && options.PrivacyPassVoprfKey is null)
        {
            return readFile;
        }

        var keyBytes = options.PrivacyPassKey is { } key ? Encoding.UTF8.GetBytes(key) : null;
        var tokenKeyBytes = options.PrivacyPassTokenKey is { } tokenKey ? Encoding.UTF8.GetBytes(tokenKey) : null;
        var voprfKeyBytes = options.PrivacyPassVoprfKey is { } voprfKey ? Encoding.UTF8.GetBytes(voprfKey) : null;

        return path => path switch
        {
            KeyPath when keyBytes is not null => keyBytes,
            TokenKeyPath when tokenKeyBytes is not null => tokenKeyBytes,
            VoprfKeyPath when voprfKeyBytes is not null => voprfKeyBytes,
            _ => (readFile ?? File.ReadAllBytes)(path),
        };
    }

    private static void ThrowIfBlank(string? key, string name)
    {
        if (key is not null && string.IsNullOrWhiteSpace(key))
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
