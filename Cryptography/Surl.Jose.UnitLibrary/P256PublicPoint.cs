using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Jose;

/// <summary>
/// The public point of a P-256 private scalar, by double-and-add over <see cref="BigInteger" />
/// (ADR-0211 decision 1). <see cref="ECParameters" /> needs <c>Q</c> and the base class library
/// cannot make a key from a seed, so a seeded test provider uses this to make the same key every run.
/// </summary>
/// <remarks>
/// This is public-key arithmetic on a test key. It is not constant time and must never hold a
/// secret that matters.
/// </remarks>
public static class P256PublicPoint
{
    private const int CoordinateBytes = 32;

    private static readonly BigInteger FieldPrime = Parse("FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF");
    private static readonly BigInteger GroupOrder = Parse("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");
    private static readonly (BigInteger X, BigInteger Y) Generator = (
        Parse("6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296"),
        Parse("4FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5"));

    /// <summary>Computes <c>privateScalar</c> times the P-256 generator.</summary>
    /// <param name="privateScalar">The private scalar <c>d</c>, big-endian, 1 to the group order minus 1.</param>
    /// <returns>The public point, each coordinate 32 bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scalar is zero or not below the group order.</exception>
    public static ECPoint Compute(ReadOnlySpan<byte> privateScalar)
    {
        var scalar = new BigInteger(privateScalar, isUnsigned: true, isBigEndian: true);

        if (scalar.IsZero || scalar >= GroupOrder)
        {
            throw new ArgumentOutOfRangeException(nameof(privateScalar), "The scalar must be from 1 to the group order minus 1.");
        }

        var point = Generator;

        for (var bit = (int)scalar.GetBitLength() - 2; bit >= 0; bit--)
        {
            point = Double(point);
            point = !((scalar >> bit) & BigInteger.One).IsZero ? Add(point, Generator) : point;
        }

        return new ECPoint { X = Coordinate(point.X), Y = Coordinate(point.Y) };
    }

    private static readonly BigInteger CurveB = Parse("5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B");

    /// <summary>Whether (<paramref name="x" />, <paramref name="y" />) is a point of P-256: both coordinates below the field prime and y^2 = x^3 - 3x + b.</summary>
    /// <param name="x">The x coordinate, big-endian.</param>
    /// <param name="y">The y coordinate, big-endian.</param>
    /// <returns><see langword="true" /> when the point is on the curve.</returns>
    public static bool IsOnCurve(ReadOnlySpan<byte> x, ReadOnlySpan<byte> y)
    {
        var px = new BigInteger(x, isUnsigned: true, isBigEndian: true);
        var py = new BigInteger(y, isUnsigned: true, isBigEndian: true);

        return px < FieldPrime
            && py < FieldPrime
            && Mod(py * py) == Mod((px * px * px) - (3 * px) + CurveB);
    }

    private static BigInteger Parse(string hex)
    {
        return BigInteger.Parse("0" + hex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Coordinate(BigInteger value)
    {
        return value.ToByteArray(isUnsigned: true, isBigEndian: true).PadLeftToLength(CoordinateBytes);
    }

    private static byte[] PadLeftToLength(this byte[] bytes, int length)
    {
        var padded = new byte[length];
        bytes.CopyTo(padded, length - bytes.Length);

        return padded;
    }

    // Chord and tangent rules on y^2 = x^3 - 3x + b. Neither the tangent at a point of P-256
    // (no point has y = 0) nor the chord through two points reached here (never equal or opposite
    // while 0 < scalar < order) is degenerate, so no infinity case is needed.
    private static (BigInteger X, BigInteger Y) Double((BigInteger X, BigInteger Y) point)
    {
        var slope = (((3 * point.X * point.X) - 3) * Invert(2 * point.Y)) % FieldPrime;

        return Finish(slope, point.X, point.X, point.X, point.Y);
    }

    private static (BigInteger X, BigInteger Y) Add((BigInteger X, BigInteger Y) first, (BigInteger X, BigInteger Y) second)
    {
        var slope = ((second.Y - first.Y) * Invert(second.X - first.X)) % FieldPrime;

        return Finish(slope, first.X, second.X, first.X, first.Y);
    }

    private static (BigInteger X, BigInteger Y) Finish(BigInteger slope, BigInteger x1, BigInteger x2, BigInteger anchorX, BigInteger anchorY)
    {
        var x = Mod((slope * slope) - x1 - x2);
        var y = Mod((slope * (anchorX - x)) - anchorY);

        return (x, y);
    }

    private static BigInteger Invert(BigInteger value)
    {
        return BigInteger.ModPow(Mod(value), FieldPrime - 2, FieldPrime);
    }

    private static BigInteger Mod(BigInteger value)
    {
        var remainder = value % FieldPrime;

        return remainder.Sign < 0 ? remainder + FieldPrime : remainder;
    }
}
