using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Cryptography.BlindRsa;
using Surl.Output;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>The keys the Privacy Pass key files hold, read before the lock (ADR-0224 decision 3).</summary>
/// <param name="IssuerKey">The issuer's private key from <c>--privacy-pass-key</c>, or <see langword="null"/>.</param>
/// <param name="TokenKey">The trusted token key from <c>--privacy-pass-token-key</c>, or <see langword="null"/>.</param>
/// <param name="VoprfKey">The type 1 issuer key from <c>--privacy-pass-voprf-key</c>, or <see langword="null"/>.</param>
internal sealed record PrivacyPassStartKeys(BlindRsaPrivateKey? IssuerKey, TokenKey? TokenKey, VoprfIssuerKey? VoprfKey = null);

/// <summary>What <see cref="PrivacyPassComposition.Compose"/> makes: the issuer and the origin, each <see langword="null"/> when not asked for.</summary>
/// <param name="Issuer">The issuer endpoint.</param>
/// <param name="Origin">The origin requirement.</param>
internal sealed record PrivacyPassComposed(PrivacyPassIssuerEndpoint? Issuer, PrivacyPassOriginRequirement? Origin);

/// <summary>
/// Composes the Privacy Pass options (ADR-0224 decisions 2, 3, 7 and 8): the key files read before the lock, the issuer (one 2048-bit RSA key
/// from a file, a seed or the operating system), the origin over the issuer's key or a trusted token key, the key ID line and the seed's warning.
/// Nothing is made without an option, so every answer is as it was. Nothing here is static state.
/// </summary>
internal static class PrivacyPassComposition
{
    private const int ModulusBits = 2048;

    private const int PublicExponent = 65537;

    /// <summary>The start-up warning of <c>--privacy-pass-seed</c>, a constant.</summary>
    internal const string SeedWarning = "surl: warning: --privacy-pass-seed makes the Privacy Pass issuer key and minted tokens predictable";

    /// <summary>Reads the files <c>--privacy-pass-key</c> and <c>--privacy-pass-token-key</c> name. A message names the file and never its content.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="readFile">The start-file seam the other start files are read through.</param>
    /// <returns>The keys, or <see langword="null"/> when neither option was given; or the failure's exit code and message after <c>surl: </c>.</returns>
    internal static (PrivacyPassStartKeys? Keys, SurlExitCode ExitCode, string? FailureMessage) ReadKeys(SurlCommandLine commandLine, Func<string, byte[]> readFile)
    {
        var (issuerKey, issuerFailure) = ReadOne(commandLine.PrivacyPassKeyFile, readFile, TryReadPrivateKey, "key file {0} must hold one 2048-bit RSA private key as a PEM");
        if (issuerFailure is not null)
        {
            return (null, SurlExitCode.CouldNotReadFile, issuerFailure);
        }

        var (tokenKey, tokenKeyFailure) = ReadOne(commandLine.PrivacyPassTokenKeyFile, readFile, TryReadTokenKey, "token key file {0} must hold one 2048-bit RSA public key as a PEM or as base64url");
        if (tokenKeyFailure is not null)
        {
            return (null, SurlExitCode.CouldNotReadFile, tokenKeyFailure);
        }

        var (voprfKey, voprfFailure) = ReadOne(commandLine.PrivacyPassVoprfKeyFile, readFile, TryReadVoprfKey, "type 1 key file {0} must hold one 48-byte secret key as 96 hexadecimal digits");
        if (voprfFailure is not null)
        {
            return (null, SurlExitCode.CouldNotReadFile, voprfFailure);
        }

        return issuerKey is null && tokenKey is null && voprfKey is null
            ? (null, SurlExitCode.Ok, null)
            : (new PrivacyPassStartKeys(issuerKey, tokenKey, voprfKey), SurlExitCode.Ok, null);
    }

    private static VoprfIssuerKey? TryReadVoprfKey(string text)
    {
        var digits = text.Trim();
        if (digits.Length != 2 * VoprfTokenFormat.ScalarLength || !digits.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        return VoprfIssuerKey.TryFromSecretKey(Convert.FromHexString(digits), out var key) ? key : null;
    }

    private static (T? Key, string? Failure) ReadOne<T>(string? path, Func<string, byte[]> readFile, Func<string, T?> parse, string mustHold)
        where T : class
    {
        if (path is null)
        {
            return (null, null);
        }

        var (text, failure) = ReadText(path, readFile);
        var key = failure is null ? parse(text!) : null;

        return key is null
            ? (null, failure ?? "(37) Privacy Pass " + string.Format(System.Globalization.CultureInfo.InvariantCulture, mustHold, path))
            : (key, null);
    }

    /// <summary>Makes the issuer of <c>--privacy-pass-issuer</c> and the origin of <c>--require-private-token</c>.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="keys">What <see cref="ReadKeys"/> read, or <see langword="null"/>.</param>
    /// <returns>The issuer and the origin; <see langword="null"/> for one the line does not ask for.</returns>
    internal static PrivacyPassComposed Compose(SurlCommandLine commandLine, PrivacyPassStartKeys? keys)
    {
        var (issuer, voprfKey) = commandLine.PrivacyPassIssuer ? ComposeIssuer(commandLine, keys) : (null, null);
        var trusted = commandLine.PrivacyPassIssuer ? issuer!.Issuer?.TokenKey : keys?.TokenKey;
        var origin = commandLine.RequirePrivateTokenPaths.Count == 0
            ? null
            : new PrivacyPassOriginRequirement(trusted, voprfKey, commandLine.RequirePrivateTokenPaths, commandLine.PrivacyPassIssuerName);

        return new PrivacyPassComposed(issuer, origin);
    }

    // Type 2 unless --privacy-pass-type names only type 1; type 1 only when named.
    private static (PrivacyPassIssuerEndpoint Issuer, VoprfIssuerKey? VoprfKey) ComposeIssuer(SurlCommandLine commandLine, PrivacyPassStartKeys? keys)
    {
        var types = commandLine.PrivacyPassTypes;
        var tokenIssuer = types.Count == 0 || types.Contains(BlindRsaTokenFormat.TokenType) ? new TokenIssuer(keys?.IssuerKey ?? MakeKey(commandLine.PrivacyPassSeed)) : null;
        var voprfKey = types.Contains(VoprfTokenFormat.TokenType) ? keys?.VoprfKey ?? MakeVoprfKey(commandLine.PrivacyPassSeed) : null;
        var voprfIssuer = voprfKey is null ? null : new VoprfTokenIssuer(voprfKey, ProofRandom(commandLine.PrivacyPassSeed));

        return (new PrivacyPassIssuerEndpoint(tokenIssuer, voprfIssuer, commandLine.PrivacyPassIssuerPath ?? PrivacyPassIssuerEndpoint.DefaultRequestPath), voprfKey);
    }

    private static VoprfIssuerKey MakeVoprfKey(long? seed) =>
        VoprfIssuerKey.Create(seed is { } given ? new SeededPrivacyPassRandom(given, SeededPrivacyPassRandom.VoprfKeyLabel) : new CryptographicPrivacyPassRandom());

    private static IPrivacyPassRandom ProofRandom(long? seed) =>
        seed is { } given ? new SeededPrivacyPassRandom(given, "voprf-proof") : new CryptographicPrivacyPassRandom();

    /// <summary>
    /// Makes the <c>privacy_pass</c> store (ADR-0224 decision 6, BL-2810), held only by an instance that is an issuer or an origin. A seeded
    /// instance draws <c>mint_token</c>'s nonces and salts from the seeded <c>nonce</c> stream, so they repeat.
    /// </summary>
    /// <param name="composed">The issuer and the origin the instance holds.</param>
    /// <param name="seed"><c>--privacy-pass-seed</c>, or <see langword="null"/>.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, or <see langword="null"/> when the instance is neither an issuer nor an origin.</returns>
    internal static DelegateStoreAdapter? ComposeStore(PrivacyPassComposed composed, long? seed, ISurlEventPublisher events)
    {
        if (composed.Issuer is null && composed.Origin is null)
        {
            return null;
        }

        IPrivacyPassRandom random = seed is { } given
            ? new SeededPrivacyPassRandom(given, SeededPrivacyPassRandom.NonceLabel)
            : new CryptographicPrivacyPassRandom();

        return new PrivacyPassStore(composed, random, events).ToStore();
    }

    /// <summary>The status line that names the issuer's key ID, made when the key did not come from a file (so a test can match it to a <c>token-key</c>).</summary>
    /// <param name="issuer">The issuer endpoint, or <see langword="null"/>.</param>
    /// <param name="keys">What <see cref="ReadKeys"/> read, or <see langword="null"/>.</param>
    /// <returns>The line, or <see langword="null"/> when there is none to write.</returns>
    internal static string? FormatKeyIdLine(PrivacyPassIssuerEndpoint? issuer, PrivacyPassStartKeys? keys) =>
        issuer?.Issuer is null || keys?.IssuerKey is not null
            ? null
            : "privacy pass issuer key id " + Convert.ToHexString(issuer.Issuer.TokenKey.KeyId);

    /// <summary>The status line that names the type 1 issuer key's ID, made when that key did not come from a file.</summary>
    /// <param name="issuer">The issuer endpoint, or <see langword="null"/>.</param>
    /// <param name="keys">What <see cref="ReadKeys"/> read, or <see langword="null"/>.</param>
    /// <returns>The line, or <see langword="null"/> when there is none to write.</returns>
    internal static string? FormatVoprfKeyIdLine(PrivacyPassIssuerEndpoint? issuer, PrivacyPassStartKeys? keys) =>
        issuer?.VoprfIssuer is null || keys?.VoprfKey is not null
            ? null
            : "privacy pass issuer type 1 key id " + Convert.ToHexString(issuer.VoprfIssuer.TokenKey.KeyId);

    /// <summary>Writes the <c>--privacy-pass-seed</c> warning, from the info level up.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.PrivacyPassSeed is not null && commandLine.LogLevel >= LogLevel.Info)
        {
            log.WriteLine(SeedWarning);
        }
    }

    private static BlindRsaPrivateKey MakeKey(long? seed)
    {
        if (seed is { } given)
        {
            var random = new PrivacyPassRandomByteSource(new SeededPrivacyPassRandom(given, SeededPrivacyPassRandom.KeyLabel));

            return BlindRsaKeyGenerator.Generate(random, ModulusBits);
        }

        using var rsa = RSA.Create(ModulusBits);

        return FromParameters(rsa.ExportParameters(includePrivateParameters: true))!;
    }

    private static (string? Text, string? Failure) ReadText(string path, Func<string, byte[]> readFile)
    {
        try
        {
            return (Encoding.UTF8.GetString(readFile(path)), null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (null, $"(37) Could not read Privacy Pass key file {path}");
        }
    }

    private static BlindRsaPrivateKey? TryReadPrivateKey(string text)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(text);

            return FromParameters(rsa.ExportParameters(includePrivateParameters: true));
        }
        catch (Exception failure) when (failure is CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    private static BlindRsaPrivateKey? FromParameters(RSAParameters parameters)
    {
        var modulus = ToInteger(parameters.Modulus!);
        if (modulus.GetBitLength() != ModulusBits || ToInteger(parameters.Exponent!) != PublicExponent)
        {
            return null;
        }

        return BlindRsaPrivateKey.FromPrimes(ToInteger(parameters.P!), ToInteger(parameters.Q!), PublicExponent);
    }

    private static TokenKey? TryReadTokenKey(string text)
    {
        var der = TryReadDer(text.Trim());
        if (der is null)
        {
            return null;
        }

        if (TokenKey.TryDecode(der, out var tokenKey))
        {
            return tokenKey;
        }

        return TryReadPlainRsaKey(der);
    }

    private static byte[]? TryReadDer(string text)
    {
        if (text.Contains("-----BEGIN", StringComparison.Ordinal))
        {
            return PemEncoding.TryFind(text, out var fields) && text[fields.Label] == "PUBLIC KEY"
                ? Convert.FromBase64String(text[fields.Base64Data])
                : null;
        }

        var standard = text.TrimEnd('=').Replace('-', '+').Replace('_', '/');
        standard = standard.PadRight(standard.Length + ((4 - (standard.Length % 4)) % 4), '=');
        try
        {
            return Convert.FromBase64String(standard);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static TokenKey? TryReadPlainRsaKey(byte[] subjectPublicKeyInfo)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(subjectPublicKeyInfo, out _);
            var parameters = rsa.ExportParameters(includePrivateParameters: false);

            return TokenKey.FromPublicKey(new BlindRsaPublicKey(ToInteger(parameters.Modulus!), ToInteger(parameters.Exponent!)));
        }
        catch (Exception failure) when (failure is CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    private static BigInteger ToInteger(byte[] bytes) => new(bytes, isUnsigned: true, isBigEndian: true);
}
