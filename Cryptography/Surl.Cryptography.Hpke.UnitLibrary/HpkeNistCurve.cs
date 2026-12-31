using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.Hpke;

/// <summary>
/// A NIST prime curve y^2 = x^3 - 3x + b (SP 800-186 section 3.2.1) as the DHKEMs use it. The Diffie-Hellman is the
/// base class library's <see cref="ECDiffieHellman" />. The public point of a private scalar is computed here by hand,
/// because not every platform imports a private key without its public point.
/// </summary>
/// <remarks>
/// <see cref="ComputePublicKey" /> is double-and-add over <see cref="BigInteger" /> and is not constant-time. That is
/// accepted for a test server: <see cref="HpkeKeyPair" /> runs it once per key, never per handshake with a kept key.
/// </remarks>
internal sealed record HpkeNistCurve(
    ECCurve Curve, int Length, BigInteger Prime, BigInteger Order, BigInteger B, BigInteger GeneratorX, BigInteger GeneratorY)
{
    private const byte Uncompressed = 0x04;

    private static readonly HpkeNistCurve P256 = new(
        ECCurve.NamedCurves.nistP256,
        32,
        Hex("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff"),
        Hex("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551"),
        Hex("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b"),
        Hex("6b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c296"),
        Hex("4fe342e2fe1a7f9b8ee7eb4a7c0f9e162bce33576b315ececbb6406837bf51f5"));

    private static readonly HpkeNistCurve P384 = new(
        ECCurve.NamedCurves.nistP384,
        48,
        Hex("fffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffeffffffff0000000000000000ffffffff"),
        Hex("ffffffffffffffffffffffffffffffffffffffffffffffffc7634d81f4372ddf581a0db248b0a77aecec196accc52973"),
        Hex("b3312fa7e23ee7e4988e056be3f82d19181d9c6efe8141120314088f5013875ac656398d8a2ed19d2a85c8edd3ec2aef"),
        Hex("aa87ca22be8b05378eb1c71ef320ad746e1d3b628ba79b9859f741e082542a385502f25dbf55296c3a545e3872760ab7"),
        Hex("3617de4a96262c6f5d9e98bf9292dc29f8f41dbd289a147ce9da3113b5f0b8c00a60b1ce1d7e819d7a431d7c90ea0e5f"));

    private static readonly HpkeNistCurve P521 = new(
        ECCurve.NamedCurves.nistP521,
        66,
        (BigInteger.One << 521) - 1,
        Hex("01fffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffa51868783bf2f966b7fcc0148f709a5d03bb5c9b8899c47aebb6fb71e91386409"),
        Hex("0051953eb9618e1c9a1f929a21a0b68540eea2da725b99b315f3b8b489918ef109e156193951ec7e937b1652c0bd3bb1bf073573df883d2c34f1ef451fd46b503f00"),
        Hex("00c6858e06b70404e9cd9e3ecb662395b4429c648139053fb521f828af606b4d3dbaa14b5e77efe75928fe1dc127a2ffa8de3348b3c1856a429bf97e7e31c2e5bd66"),
        Hex("011839296a789a3bc0045c8a5fb42c7d1bd998f54449579b446817afbd17273e662c97ee72995ef42640c550b9013fad0761353c7086a272c24088be94769fd16650"));

    /// <summary>The size in bytes of an uncompressed point.</summary>
    public int PointLength => 1 + (2 * Length);

    /// <summary>The curve of a NIST DHKEM.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The KEM is not one of the three NIST ones.</exception>
    public static HpkeNistCurve Of(HpkeKem kem) => kem switch
    {
        HpkeKem.DhKemP256HkdfSha256 => P256,
        HpkeKem.DhKemP384HkdfSha384 => P384,
        HpkeKem.DhKemP521HkdfSha512 => P521,
        _ => throw new ArgumentOutOfRangeException(nameof(kem), kem, "Not a KEM this library implements."),
    };

    /// <summary>The uncompressed point <paramref name="privateKey" /> times the generator.</summary>
    /// <exception cref="ArgumentException">The scalar is zero or not below the curve's order.</exception>
    public byte[] ComputePublicKey(ReadOnlySpan<byte> privateKey)
    {
        BigInteger scalar = new(privateKey, isUnsigned: true, isBigEndian: true);
        if (scalar.IsZero || scalar >= Order)
        {
            throw new ArgumentException("A NIST private key is a number from 1 to the curve's order minus 1.", nameof(privateKey));
        }

        (BigInteger X, BigInteger Y) point = (GeneratorX, GeneratorY);
        for (int bit = (int)scalar.GetBitLength() - 2; bit >= 0; bit--)
        {
            // Neither step meets the point at infinity while 0 < scalar < order.
            point = Chord(point, point, Divide((3 * point.X * point.X) - 3, 2 * point.Y));
            if (!(scalar >> bit).IsEven)
            {
                point = Chord(point, (GeneratorX, GeneratorY), Divide(GeneratorY - point.Y, GeneratorX - point.X));
            }
        }

        byte[] encoded = new byte[PointLength];
        encoded[0] = Uncompressed;
        Write(point.X, encoded.AsSpan(1, Length));
        Write(point.Y, encoded.AsSpan(1 + Length, Length));
        return encoded;
    }

    /// <summary>The Diffie-Hellman value of RFC 9180 section 7.1.1: the x-coordinate of the shared point.</summary>
    /// <param name="privateKey">This side's scalar.</param>
    /// <param name="publicKey">The point <see cref="ComputePublicKey" /> gave for it.</param>
    /// <param name="peerPublicKey">The other side's uncompressed point.</param>
    /// <exception cref="CryptographicException">The peer's bytes are not an uncompressed point of the curve (section 7.1.4).</exception>
    public byte[] ComputeSharedX(byte[] privateKey, ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> peerPublicKey)
    {
        if (!IsPoint(peerPublicKey))
        {
            throw new CryptographicException("The peer's key is not an uncompressed point of the curve.");
        }

        ECParameters own = new() { Curve = Curve, D = privateKey, Q = PointOf(publicKey) };
        using ECDiffieHellman key = ECDiffieHellman.Create(own);
        using ECDiffieHellman peer = ECDiffieHellman.Create(new ECParameters { Curve = Curve, Q = PointOf(peerPublicKey) });
        return key.DeriveRawSecretAgreement(peer.PublicKey);
    }

    private static BigInteger Hex(string value) => BigInteger.Parse("0" + value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private ECPoint PointOf(ReadOnlySpan<byte> encoded) =>
        new() { X = encoded.Slice(1, Length).ToArray(), Y = encoded[(1 + Length)..].ToArray() };

    private bool IsPoint(ReadOnlySpan<byte> encoded)
    {
        if (encoded.Length != PointLength || encoded[0] != Uncompressed)
        {
            return false;
        }

        BigInteger x = new(encoded.Slice(1, Length), isUnsigned: true, isBigEndian: true);
        BigInteger y = new(encoded[(1 + Length)..], isUnsigned: true, isBigEndian: true);
        return x < Prime && y < Prime && Mod(y * y) == Mod((x * x * x) - (3 * x) + B);
    }

    /// <summary>The third point of the line of <paramref name="slope" /> through two points, reflected.</summary>
    private (BigInteger X, BigInteger Y) Chord((BigInteger X, BigInteger Y) first, (BigInteger X, BigInteger Y) second, BigInteger slope)
    {
        BigInteger x = Mod((slope * slope) - first.X - second.X);
        return (x, Mod((slope * (first.X - x)) - first.Y));
    }

    private BigInteger Divide(BigInteger dividend, BigInteger divisor) =>
        Mod(dividend * BigInteger.ModPow(Mod(divisor), Prime - 2, Prime));

    private BigInteger Mod(BigInteger value)
    {
        BigInteger remainder = value % Prime;
        return remainder.Sign < 0 ? remainder + Prime : remainder;
    }

    private static void Write(BigInteger value, Span<byte> destination) =>
        _ = value.TryWriteBytes(destination[(destination.Length - value.GetByteCount(isUnsigned: true))..], out _, isUnsigned: true, isBigEndian: true);
}
