using System.Globalization;
using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary>The NIST P-384 (secp384r1) domain parameters, as <see cref="BigInteger" /> constants. All are immutable.</summary>
internal static class P384Curve
{
    /// <summary>Bytes in a field element or a scalar.</summary>
    internal const int FieldLength = 48;

    /// <summary>Bytes in a compressed point (SEC1): a parity prefix and the x coordinate.</summary>
    internal const int CompressedPointLength = 49;

    /// <summary>The field prime <c>p = 2^384 - 2^128 - 2^96 + 2^32 - 1</c>.</summary>
    internal static readonly BigInteger FieldPrime =
        BigInteger.Pow(2, 384) - BigInteger.Pow(2, 128) - BigInteger.Pow(2, 96) + BigInteger.Pow(2, 32) - 1;

    /// <summary>The curve coefficient <c>a = -3</c>, as <c>p - 3</c>.</summary>
    internal static readonly BigInteger CoefficientA = FieldPrime - 3;

    /// <summary>The curve coefficient <c>b</c> of <c>y^2 = x^3 + ax + b</c>.</summary>
    internal static readonly BigInteger CoefficientB = FromHexadecimal(
        "B3312FA7E23EE7E4988E056BE3F82D19181D9C6EFE8141120314088F5013875AC656398D8A2ED19D2A85C8EDD3EC2AEF");

    /// <summary>The order of the group, <c>n</c>, a prime; the cofactor is 1.</summary>
    internal static readonly BigInteger GroupOrder = FromHexadecimal(
        "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFC7634D81F4372DDF581A0DB248B0A77AECEC196ACCC52973");

    /// <summary>The x coordinate of the generator.</summary>
    internal static readonly BigInteger GeneratorX = FromHexadecimal(
        "AA87CA22BE8B05378EB1C71EF320AD746E1D3B628BA79B9859F741E082542A385502F25DBF55296C3A545E3872760AB7");

    /// <summary>The y coordinate of the generator.</summary>
    internal static readonly BigInteger GeneratorY = FromHexadecimal(
        "3617DE4A96262C6F5D9E98BF9292DC29F8F41DBD289A147CE9DA3113B5F0B8C00A60B1CE1D7E819D7A431D7C90EA0E5F");

    private static BigInteger FromHexadecimal(string digits) =>
        BigInteger.Parse("0" + digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
}
