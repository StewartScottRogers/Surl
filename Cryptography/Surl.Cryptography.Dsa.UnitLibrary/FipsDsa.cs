using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.Dsa;

/// <summary>
/// DSA signing and verifying as FIPS 186-4, sections 4.6 and 4.7, has them, built by hand with
/// <see cref="BigInteger"/> (ADR-0235): the platform's DSA on macOS now and then fails to sign a
/// valid key's data, or rejects a right signature. The caller hashes the message and encodes r
/// and s as its protocol says. <b>Not constant-time.</b>
/// </summary>
public static class FipsDsa
{
    /// <summary>The longest p, in bits, a signature is checked under, which bounds the work a peer's key costs.</summary>
    public const int MaxVerifiedPrimeBits = 10_000;

    /// <summary>The longest q, in bits, a signature is checked under: FIPS 186-4's largest.</summary>
    public const int MaxVerifiedSubgroupBits = 256;

    // Bytes drawn beyond q's length for k, so reducing them modulo q - 1 has a bias below 2^-64
    // (FIPS 186-4, appendix B.2.1).
    private const int ExtraRandomBytes = 8;

    /// <summary>
    /// Signs a hash with a secret k drawn from <see cref="RandomNumberGenerator"/>.
    /// </summary>
    /// <param name="key">A valid private key; q must be prime, as every DSA key's is.</param>
    /// <param name="hash">The message's hash, whole: its leftmost bits, as many as q has, are signed.</param>
    /// <returns>r and s, each from 1 to q - 1.</returns>
    public static (BigInteger R, BigInteger S) Sign(DsaPrivateKey key, ReadOnlySpan<byte> hash)
    {
        ArgumentNullException.ThrowIfNull(key);

        return Sign(key, hash, () => RandomK(key.Q));
    }

    /// <summary>
    /// Whether r and s are <paramref name="key"/>'s signature of the hash. The answer is
    /// <see langword="false"/>, never an exception, for r or s outside 1 to q - 1 and for a key
    /// whose values form no DSA key: p or q even, q not between 1 and p, p longer than
    /// <see cref="MaxVerifiedPrimeBits"/> or q than <see cref="MaxVerifiedSubgroupBits"/>, or g
    /// or y not between 1 and p.
    /// </summary>
    /// <param name="key">The public key, from anywhere.</param>
    /// <param name="hash">The message's hash, whole.</param>
    /// <param name="r">The signature's r.</param>
    /// <param name="s">The signature's s.</param>
    /// <returns>Whether the signature verifies.</returns>
    public static bool Verify(DsaPublicKey key, ReadOnlySpan<byte> hash, BigInteger r, BigInteger s)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!FormsKey(key) || !IsBetween(r, BigInteger.Zero, key.Q) || !IsBetween(s, BigInteger.Zero, key.Q))
        {
            return false;
        }

        var (p, q, g, y) = key;
        var w = InverseModuloPrime(s, q);
        var u1 = LeftmostBits(hash, q) * w % q;
        var u2 = r * w % q;

        return BigInteger.ModPow(g, u1, p) * BigInteger.ModPow(y, u2, p) % p % q == r;
    }

    // Draws another k whenever r or s comes out zero; a test gives the k of a published vector.
    internal static (BigInteger R, BigInteger S) Sign(DsaPrivateKey key, ReadOnlySpan<byte> hash, Func<BigInteger> nextK)
    {
        var z = LeftmostBits(hash, key.Q);
        BigInteger r;
        BigInteger s;
        do
        {
            var k = nextK();
            r = BigInteger.ModPow(key.G, k, key.P) % key.Q;
            s = InverseModuloPrime(k, key.Q) * (z + (key.X * r)) % key.Q;
        }
        while (r.IsZero || s.IsZero);

        return (r, s);
    }

    private static bool FormsKey(DsaPublicKey key) =>
        FormsModuli(key.P, key.Q) && IsBetween(key.G, BigInteger.One, key.P) && IsBetween(key.Y, BigInteger.One, key.P);

    private static bool FormsModuli(BigInteger p, BigInteger q) =>
        IsBetween(q, BigInteger.One, p)
        && !p.IsEven
        && !q.IsEven
        && p.GetBitLength() <= MaxVerifiedPrimeBits
        && q.GetBitLength() <= MaxVerifiedSubgroupBits;

    // Whether low < value < high.
    private static bool IsBetween(BigInteger value, BigInteger low, BigInteger high) => value > low && value < high;

    // FIPS 186-4, sections 4.6 and 4.7: z is the leftmost min(N, outlen) bits of the hash.
    private static BigInteger LeftmostBits(ReadOnlySpan<byte> hash, BigInteger q)
    {
        var value = new BigInteger(hash, isUnsigned: true, isBigEndian: true);

        return value >> Math.Max(0, (8 * hash.Length) - (int)q.GetBitLength());
    }

    // Fermat's little theorem: q is prime in every DSA key.
    private static BigInteger InverseModuloPrime(BigInteger value, BigInteger q) => BigInteger.ModPow(value, q - 2, q);

    private static BigInteger RandomK(BigInteger q)
    {
        var bytes = RandomNumberGenerator.GetBytes(q.GetByteCount(isUnsigned: true) + ExtraRandomBytes);

        return (new BigInteger(bytes, isUnsigned: true, isBigEndian: true) % (q - 1)) + 1;
    }
}
