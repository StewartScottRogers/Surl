using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary>A point of the P-384 group in affine coordinates, or the identity. Immutable.</summary>
internal sealed class P384Point
{
    private P384Point(BigInteger x, BigInteger y, bool isIdentity)
    {
        X = x;
        Y = y;
        IsIdentity = isIdentity;
    }

    /// <summary>The group identity (the point at infinity).</summary>
    internal static P384Point Identity { get; } = new(BigInteger.Zero, BigInteger.Zero, true);

    /// <summary>The generator <c>G</c>.</summary>
    internal static P384Point Generator { get; } = FromCoordinates(P384Curve.GeneratorX, P384Curve.GeneratorY);

    internal bool IsIdentity { get; }

    /// <summary>The x coordinate; zero for the identity.</summary>
    internal BigInteger X { get; }

    /// <summary>The y coordinate; zero for the identity.</summary>
    internal BigInteger Y { get; }

    /// <summary>A point from coordinates already known to satisfy the curve equation.</summary>
    internal static P384Point FromCoordinates(BigInteger x, BigInteger y) => new(x, y, false);

    /// <summary>Whether the coordinates satisfy <c>y^2 = x^3 + ax + b</c> (the identity does too).</summary>
    internal bool IsOnCurve() => IsIdentity || P384Field.Square(Y) == P384Field.CurveEquation(X);

    internal P384Point Add(P384Point other) => P384JacobianMath.Add(this, other);

    internal P384Point Negate() => IsIdentity ? this : new P384Point(X, P384Field.Negate(Y), false);

    /// <summary>This point times a non-negative scalar.</summary>
    internal P384Point Multiply(BigInteger scalar) => P384JacobianMath.Multiply(this, scalar);

    /// <summary>The SEC1 compressed encoding (49 bytes); the identity is the single byte zero.</summary>
    internal byte[] Serialize()
    {
        if (IsIdentity)
        {
            return [0];
        }

        var encoded = new byte[P384Curve.CompressedPointLength];
        encoded[0] = P384Field.IsOdd(Y) ? (byte)3 : (byte)2;
        IntegerEncoding.WriteBigEndian(X, encoded.AsSpan(1));
        return encoded;
    }

    /// <summary>Reads a compressed point and refuses anything that is not a valid non-identity point of the curve.</summary>
    internal static bool TryDeserialize(ReadOnlySpan<byte> encoded, [NotNullWhen(true)] out P384Point? point)
    {
        point = null;
        if (encoded.Length != P384Curve.CompressedPointLength || encoded[0] is not (2 or 3))
        {
            return false;
        }

        var x = IntegerEncoding.ReadBigEndian(encoded[1..]);
        if (x >= P384Curve.FieldPrime || !P384Field.TrySquareRoot(P384Field.CurveEquation(x), out var y))
        {
            return false;
        }

        var wantsOddY = encoded[0] == 3;
        point = new P384Point(x, P384Field.IsOdd(y) == wantsOddY ? y : P384Field.Negate(y), false);
        return true;
    }
}
