using System.Numerics;
using Surl.Cryptography.BlindRsa;
using Surl.PrivacyPass;

namespace Surl.Protocol.Http;

/// <summary>
/// Two token keys built from fixed primes, so every run sees the same keys (a key made by <c>RSA.Create</c> each run made the test of a failing
/// blind signature flaky): a good one, and a second whose private half is wrong so that signing fails RFC 9474's own check.
/// </summary>
internal static class PrivacyPassTestKeys
{
    // One 2048-bit key's primes, fixed. They are test data, never a real key.
    private const string PrimeP = "E079CC7049199095973FDCD3B97DA2563BD827201A5CBB0DCF0B385E6357A3017D36B72F6B3489E794CA17FFDF08DE4D7FF28A27DC1D766B3A7BBDF09CE897AF80BC9F892149DC73C2D08E3039F94DE404E51B171509E23A736ED6F44FE933CC968E93F77841B60198A948112D7F1B38A96377436B53BFE910F058995DD64D17";

    private const string PrimeQ = "C72763EF56E656FA61A3164636029A0ADF0DF3D8F51E39FBF21F46C19FC060B8856DBE26FF9A6A7962575A8CD5E5BF9A7E403DA920C927C1BC07C534AE365B6A5980466D4BE251C230EC08DF97487BFEDCF3FAE0D93808757EEDB4ED406C45D5C7951CB072C2A1733D81236D6D02525C819FF17B27FEA65ECF60903C9438409B";

    private static readonly Lazy<(BlindRsaPrivateKey Good, BlindRsaPrivateKey Broken)> Keys = new(Make);

    public static BlindRsaPrivateKey Good => Keys.Value.Good;

    public static BlindRsaPrivateKey Broken => Keys.Value.Broken;

    private static readonly Lazy<VoprfIssuerKey> VoprfKeys = new(() => VoprfIssuerKey.Create(new SeededPrivacyPassRandom(5, SeededPrivacyPassRandom.KeyLabel)));

    /// <summary>A fixed type 1 issuer key, the same every run.</summary>
    public static VoprfIssuerKey VoprfKey => VoprfKeys.Value;

    public static VoprfTokenIssuer VoprfIssuer() => new(VoprfKey, new SeededPrivacyPassRandom(5, "proof"));

    /// <summary>An endpoint that serves type 1 only.</summary>
    public static PrivacyPassIssuerEndpoint VoprfEndpoint(string path = PrivacyPassIssuerEndpoint.DefaultRequestPath) => new(null, VoprfIssuer(), path);

    /// <summary>An endpoint that serves both token types.</summary>
    public static PrivacyPassIssuerEndpoint BothEndpoint(string path = PrivacyPassIssuerEndpoint.DefaultRequestPath) => new(Issuer(), VoprfIssuer(), path);

    public static TokenIssuer Issuer() => new(Good);

    public static PrivacyPassIssuerEndpoint Endpoint(string path = PrivacyPassIssuerEndpoint.DefaultRequestPath) => new(Issuer(), path);

    // The broken key has a q that is a multiple of three, so it is no prime and the CRT signature does not verify.
    private static (BlindRsaPrivateKey, BlindRsaPrivateKey) Make()
    {
        var p = BigInteger.Parse("0" + PrimeP, System.Globalization.NumberStyles.AllowHexSpecifier);
        var q = BigInteger.Parse("0" + PrimeQ, System.Globalization.NumberStyles.AllowHexSpecifier);
        var e = new BigInteger(BlindRsaKeyGenerator.PublicExponent);
        var composite = q;
        while (!(composite % 3).IsZero)
        {
            composite += 2;
        }

        // Two more multiples of three on: a composite whose factor 3 is no factor of the fixed test token's encoded message (when it is, the requester
        // refuses to blind it with invalid input, which is what made the test flaky when the key was random).
        composite += 12;

        return (BlindRsaPrivateKey.FromPrimes(p, q, e), BlindRsaPrivateKey.FromPrimes(p, composite, e));
    }
}
