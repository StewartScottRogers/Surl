using System.Numerics;
using System.Security.Cryptography;
using Surl.Cryptography.BlindRsa;
using Surl.PrivacyPass;

namespace Surl.Protocol.Http;

/// <summary>A token key made once per test run, and a second whose private half is wrong so that signing fails RFC 9474's own check.</summary>
internal static class PrivacyPassTestKeys
{
    private static readonly Lazy<(BlindRsaPrivateKey Good, BlindRsaPrivateKey Broken)> Keys = new(Make);

    public static BlindRsaPrivateKey Good => Keys.Value.Good;

    public static BlindRsaPrivateKey Broken => Keys.Value.Broken;

    public static TokenIssuer Issuer() => new(Good);

    public static PrivacyPassIssuerEndpoint Endpoint(string path = PrivacyPassIssuerEndpoint.DefaultRequestPath) => new(Issuer(), path);

    // The broken key has a q that is a multiple of three, so it is no prime and the CRT signature does not verify.
    private static (BlindRsaPrivateKey, BlindRsaPrivateKey) Make()
    {
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(true);
        var p = new BigInteger(parameters.P!, isUnsigned: true, isBigEndian: true);
        var q = new BigInteger(parameters.Q!, isUnsigned: true, isBigEndian: true);
        var e = new BigInteger(parameters.Exponent!, isUnsigned: true, isBigEndian: true);
        var composite = q;
        while (!(composite % 3).IsZero)
        {
            composite += 2;
        }

        return (BlindRsaPrivateKey.FromPrimes(p, q, e), BlindRsaPrivateKey.FromPrimes(p, composite, e));
    }
}
