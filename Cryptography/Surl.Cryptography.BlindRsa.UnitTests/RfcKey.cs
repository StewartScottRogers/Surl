using System.Numerics;

namespace Surl.Cryptography.BlindRsa.UnitTests;

/// <summary>The 4096-bit key of RFC 9474 Appendix A.</summary>
internal static class RfcKey
{
    public static BigInteger PrimeP { get; } = ToInteger(Rfc9474Vector.PrimeP);

    public static BigInteger PrimeQ { get; } = ToInteger(Rfc9474Vector.PrimeQ);

    public static BigInteger PublicExponent { get; } = ToInteger(Rfc9474Vector.PublicExponent);

    public static BlindRsaPrivateKey PrivateKey { get; } = BlindRsaPrivateKey.FromPrimes(PrimeP, PrimeQ, PublicExponent);

    public static BlindRsaPublicKey PublicKey => PrivateKey.PublicKey;

    public static BigInteger ToInteger(byte[] bytes) => new(bytes, isUnsigned: true, isBigEndian: true);

    /// <summary>The variant each Appendix A vector is for, in <see cref="Rfc9474Vector.All" /> order.</summary>
    public static BlindRsaVariant VariantOf(int vectorIndex) => vectorIndex switch
    {
        0 => BlindRsaVariant.Sha384PssRandomized,
        1 => BlindRsaVariant.Sha384PssZeroRandomized,
        2 => BlindRsaVariant.Sha384PssDeterministic,
        _ => BlindRsaVariant.Sha384PssZeroDeterministic,
    };
}
