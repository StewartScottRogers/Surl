using System.Security.Cryptography;

namespace Surl.Jose.UnitTests;

/// <summary>Keys and tokens the tests share; every key here is a published or throwaway test key.</summary>
internal static class TestKeys
{
    public static RSA Rfc7515Rsa()
    {
        var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters
        {
            Modulus = Decode(Rfc7515Examples.RsaModulus),
            Exponent = Decode(Rfc7515Examples.RsaExponent),
            D = Decode(Rfc7515Examples.RsaPrivateExponent),
            P = Decode(Rfc7515Examples.RsaPrimeP),
            Q = Decode(Rfc7515Examples.RsaPrimeQ),
            DP = Decode(Rfc7515Examples.RsaExponentP),
            DQ = Decode(Rfc7515Examples.RsaExponentQ),
            InverseQ = Decode(Rfc7515Examples.RsaCoefficient),
        });

        return rsa;
    }

    public static JsonWebKey Rfc7515RsaPublic()
    {
        using var rsa = Rfc7515Rsa();

        return JsonWebKey.FromRsa(rsa);
    }

    public static ECDsa Rfc7515Ec()
    {
        return ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Decode(Rfc7515Examples.EcD),
            Q = new ECPoint { X = Decode(Rfc7515Examples.EcX), Y = Decode(Rfc7515Examples.EcY) },
        });
    }

    public static JsonWebKey Rfc7515EcPublic()
    {
        using var ecdsa = Rfc7515Ec();

        return JsonWebKey.FromEcdsa(ecdsa);
    }

    public static byte[] Decode(string base64Url)
    {
        Assert.IsTrue(Base64Url.TryDecode(base64Url, out var bytes));

        return bytes;
    }

    public static string Compact(string header, string payload, string signature)
    {
        return header + "." + payload + "." + signature;
    }

    public static string Part(string text)
    {
        return Base64Url.Encode(System.Text.Encoding.UTF8.GetBytes(text));
    }
}
