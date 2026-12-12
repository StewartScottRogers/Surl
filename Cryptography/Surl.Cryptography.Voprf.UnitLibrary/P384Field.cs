using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary>Arithmetic modulo the P-384 field prime. Every result is in <c>[0, p)</c>. Not constant-time.</summary>
internal static class P384Field
{
    private static readonly BigInteger SquareRootExponent = (P384Curve.FieldPrime + 1) / 4;

    private static readonly BigInteger InverseExponent = P384Curve.FieldPrime - 2;

    internal static BigInteger Reduce(BigInteger value)
    {
        var remainder = value % P384Curve.FieldPrime;
        return remainder.Sign < 0 ? remainder + P384Curve.FieldPrime : remainder;
    }

    internal static BigInteger Add(BigInteger left, BigInteger right) => Reduce(left + right);

    internal static BigInteger Subtract(BigInteger left, BigInteger right) => Reduce(left - right);

    internal static BigInteger Multiply(BigInteger left, BigInteger right) => Reduce(left * right);

    internal static BigInteger Square(BigInteger value) => Reduce(value * value);

    internal static BigInteger Negate(BigInteger value) => Reduce(-value);

    /// <summary>The inverse of a non-zero value, by Fermat's little theorem; zero gives zero (<c>inv0</c> of RFC 9380).</summary>
    internal static BigInteger Invert(BigInteger value) => BigInteger.ModPow(value, InverseExponent, P384Curve.FieldPrime);

    /// <summary>The right-hand side of the curve equation, <c>x^3 + ax + b</c>.</summary>
    internal static BigInteger CurveEquation(BigInteger x) =>
        Add(Add(Multiply(Square(x), x), Multiply(P384Curve.CoefficientA, x)), P384Curve.CoefficientB);

    /// <summary>The value's square root when it is a square. <c>p</c> is 3 modulo 4, so it is <c>value^((p+1)/4)</c>.</summary>
    internal static bool TrySquareRoot(BigInteger value, out BigInteger root)
    {
        root = SquareRootCandidate(value);
        return Square(root) == value;
    }

    /// <summary><c>value^((p+1)/4)</c>: the square root when <paramref name="value" /> is a square, some other number when it is not.</summary>
    internal static BigInteger SquareRootCandidate(BigInteger value) =>
        BigInteger.ModPow(value, SquareRootExponent, P384Curve.FieldPrime);

    /// <summary><c>sgn0</c> of RFC 9380 section 4.1 for a prime field: the lowest bit.</summary>
    internal static bool IsOdd(BigInteger value) => !value.IsEven;
}
