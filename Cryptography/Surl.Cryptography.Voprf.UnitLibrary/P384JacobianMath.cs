using System.Numerics;
using Jacobian = (System.Numerics.BigInteger X, System.Numerics.BigInteger Y, System.Numerics.BigInteger Z);

namespace Surl.Cryptography.Voprf;

/// <summary>
/// Point addition, doubling and scalar multiplication in Jacobian coordinates (<c>x = X/Z^2</c>, <c>y = Y/Z^3</c>; <c>Z = 0</c> is
/// the identity) with the formulas "dbl-2001-b" and "add-2007-bl" of the Explicit-Formulas Database, for <c>a = -3</c>.
/// Double-and-add on <see cref="BigInteger" />: correct for every input, not constant-time.
/// </summary>
internal static class P384JacobianMath
{
    private static Jacobian Infinity => (BigInteger.One, BigInteger.One, BigInteger.Zero);

    internal static P384Point Add(P384Point left, P384Point right) => ToAffine(Add(FromAffine(left), FromAffine(right)));

    internal static P384Point Multiply(P384Point point, BigInteger scalar)
    {
        var addend = FromAffine(point);
        var result = Infinity;
        for (var bit = (int)scalar.GetBitLength() - 1; bit >= 0; bit--)
        {
            result = Double(result);
            if (!(scalar >> bit).IsEven)
            {
                result = Add(result, addend);
            }
        }

        return ToAffine(result);
    }

    private static Jacobian FromAffine(P384Point point) =>
        point.IsIdentity ? Infinity : (point.X, point.Y, BigInteger.One);

    private static P384Point ToAffine(Jacobian point)
    {
        if (point.Z.IsZero)
        {
            return P384Point.Identity;
        }

        var inverse = P384Field.Invert(point.Z);
        var inverseSquared = P384Field.Square(inverse);
        return P384Point.FromCoordinates(
            P384Field.Multiply(point.X, inverseSquared),
            P384Field.Multiply(point.Y, P384Field.Multiply(inverseSquared, inverse)));
    }

    private static Jacobian Double(Jacobian point)
    {
        var delta = P384Field.Square(point.Z);
        var gamma = P384Field.Square(point.Y);
        var beta = P384Field.Multiply(point.X, gamma);
        var alpha = P384Field.Multiply(3, P384Field.Multiply(P384Field.Subtract(point.X, delta), P384Field.Add(point.X, delta)));
        var x3 = P384Field.Subtract(P384Field.Square(alpha), P384Field.Multiply(8, beta));
        var z3 = P384Field.Subtract(P384Field.Subtract(P384Field.Square(P384Field.Add(point.Y, point.Z)), gamma), delta);
        var y3 = P384Field.Subtract(
            P384Field.Multiply(alpha, P384Field.Subtract(P384Field.Multiply(4, beta), x3)),
            P384Field.Multiply(8, P384Field.Square(gamma)));
        return (x3, y3, z3);
    }

    private static Jacobian Add(Jacobian left, Jacobian right)
    {
        if (left.Z.IsZero)
        {
            return right;
        }

        if (right.Z.IsZero)
        {
            return left;
        }

        var leftZSquared = P384Field.Square(left.Z);
        var rightZSquared = P384Field.Square(right.Z);
        var u1 = P384Field.Multiply(left.X, rightZSquared);
        var u2 = P384Field.Multiply(right.X, leftZSquared);
        var s1 = P384Field.Multiply(left.Y, P384Field.Multiply(right.Z, rightZSquared));
        var s2 = P384Field.Multiply(right.Y, P384Field.Multiply(left.Z, leftZSquared));
        return AddDistinctXOrDecide(left, right, (u1, u2, s1, s2, leftZSquared, rightZSquared));
    }

    private static Jacobian AddDistinctXOrDecide(
        Jacobian left,
        Jacobian right,
        (BigInteger U1, BigInteger U2, BigInteger S1, BigInteger S2, BigInteger LeftZSquared, BigInteger RightZSquared) parts)
    {
        var h = P384Field.Subtract(parts.U2, parts.U1);
        var r = P384Field.Multiply(2, P384Field.Subtract(parts.S2, parts.S1));
        if (h.IsZero)
        {
            return r.IsZero ? Double(left) : Infinity;
        }

        var i = P384Field.Square(P384Field.Multiply(2, h));
        var j = P384Field.Multiply(h, i);
        var v = P384Field.Multiply(parts.U1, i);
        var x3 = P384Field.Subtract(P384Field.Subtract(P384Field.Square(r), j), P384Field.Multiply(2, v));
        var y3 = P384Field.Subtract(
            P384Field.Multiply(r, P384Field.Subtract(v, x3)),
            P384Field.Multiply(2, P384Field.Multiply(parts.S1, j)));
        var zSum = P384Field.Square(P384Field.Add(left.Z, right.Z));
        var z3 = P384Field.Multiply(P384Field.Subtract(P384Field.Subtract(zSum, parts.LeftZSquared), parts.RightZSquared), h);
        return (x3, y3, z3);
    }
}
