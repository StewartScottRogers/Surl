using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.Voprf;

/// <summary>
/// RFC 9380's <c>P384_XMD:SHA-384_SSWU_RO_</c> (hash_to_curve, section 3) and the <c>hash_to_field</c> that RFC 9497 uses for
/// scalars (section 4.4), both with <c>expand_message_xmd</c> over SHA-384 and <c>L = 72</c>.
/// </summary>
internal static class P384HashToCurve
{
    /// <summary><c>L = ceil((ceil(log2(p)) + k) / 8)</c> with <c>k = 192</c> for P-384.</summary>
    internal const int ExpandedLength = 72;

    /// <summary>The simplified SWU constant <c>Z = -12</c>, as <c>p - 12</c>.</summary>
    private static readonly BigInteger NonSquareZ = P384Curve.FieldPrime - 12;

    /// <summary><c>hash_to_curve(msg)</c> with the given domain separation tag. The cofactor is 1, so nothing is cleared.</summary>
    internal static P384Point HashToCurve(ReadOnlySpan<byte> message, ReadOnlySpan<byte> domainSeparationTag)
    {
        var uniform = ExpandMessageXmd.Expand(message, domainSeparationTag, 2 * ExpandedLength, HashAlgorithmName.SHA384);
        var first = MapToCurve(P384Field.Reduce(IntegerEncoding.ReadBigEndian(uniform.AsSpan(0, ExpandedLength))));
        var second = MapToCurve(P384Field.Reduce(IntegerEncoding.ReadBigEndian(uniform.AsSpan(ExpandedLength))));
        return first.Add(second);
    }

    /// <summary><c>hash_to_field</c> with <c>count = 1</c> modulo the group order: RFC 9497's <c>HashToScalar</c>.</summary>
    internal static BigInteger HashToScalar(ReadOnlySpan<byte> message, ReadOnlySpan<byte> domainSeparationTag)
    {
        var uniform = ExpandMessageXmd.Expand(message, domainSeparationTag, ExpandedLength, HashAlgorithmName.SHA384);
        return P384Scalar.Reduce(IntegerEncoding.ReadBigEndian(uniform));
    }

    /// <summary><c>map_to_curve_simple_swu</c> (RFC 9380 section 6.6.2, straight-line version) for <c>A = -3</c>, <c>B = b</c>, <c>Z = -12</c>.</summary>
    internal static P384Point MapToCurve(BigInteger u)
    {
        var zUSquared = P384Field.Multiply(NonSquareZ, P384Field.Square(u));
        var denominator = P384Field.Add(P384Field.Square(zUSquared), zUSquared);
        var x1 = FirstCandidateX(denominator);
        var gx1 = P384Field.CurveEquation(x1);
        var firstIsSquare = P384Field.TrySquareRoot(gx1, out var y);
        var x = x1;
        if (!firstIsSquare)
        {
            x = P384Field.Multiply(zUSquared, x1);
            y = P384Field.SquareRootCandidate(P384Field.CurveEquation(x));
        }

        return P384Point.FromCoordinates(x, P384Field.IsOdd(u) == P384Field.IsOdd(y) ? y : P384Field.Negate(y));
    }

    /// <summary><c>x1 = (-B / A) * (1 + 1/denominator)</c>, or <c>B / (Z * A)</c> when the denominator is zero.</summary>
    private static BigInteger FirstCandidateX(BigInteger denominator)
    {
        var inverseA = P384Field.Invert(P384Curve.CoefficientA);
        if (denominator.IsZero)
        {
            return P384Field.Multiply(P384Curve.CoefficientB, P384Field.Invert(P384Field.Multiply(NonSquareZ, P384Curve.CoefficientA)));
        }

        var onePlusInverse = P384Field.Add(BigInteger.One, P384Field.Invert(denominator));
        return P384Field.Multiply(P384Field.Multiply(P384Field.Negate(P384Curve.CoefficientB), inverseA), onePlusInverse);
    }
}
