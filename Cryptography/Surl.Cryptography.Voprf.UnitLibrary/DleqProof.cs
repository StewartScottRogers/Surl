using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary>The batched discrete-logarithm-equivalence proof of RFC 9497 section 2.2: <c>GenerateProof</c> and <c>VerifyProof</c> over P-384.</summary>
internal static class DleqProof
{
    /// <summary>The proof <c>[c, s]</c> that <c>k * A == B</c> and <c>k * C[i] == D[i]</c> for every <c>i</c>, with <paramref name="randomScalar" /> as <c>r</c>.</summary>
    internal static (BigInteger C, BigInteger S) Generate(
        BigInteger k,
        P384Point a,
        P384Point b,
        IReadOnlyList<P384Point> c,
        IReadOnlyList<P384Point> d,
        BigInteger randomScalar)
    {
        var m = Combine(CompositeScalars(b, c, d), c);
        var z = m.Multiply(k);
        var challenge = Challenge(b, m, z, a.Multiply(randomScalar), m.Multiply(randomScalar));
        return (challenge, P384Scalar.Reduce(randomScalar - (challenge * k)));
    }

    /// <summary>Whether <c>[c, s]</c> proves that <c>A</c> and <c>B</c> and each <c>C[i]</c> and <c>D[i]</c> share one discrete logarithm.</summary>
    internal static bool Verify(
        P384Point a,
        P384Point b,
        IReadOnlyList<P384Point> c,
        IReadOnlyList<P384Point> d,
        BigInteger challenge,
        BigInteger response)
    {
        var scalars = CompositeScalars(b, c, d);
        var m = Combine(scalars, c);
        var z = Combine(scalars, d);
        var t2 = a.Multiply(response).Add(b.Multiply(challenge));
        var t3 = m.Multiply(response).Add(z.Multiply(challenge));
        return Challenge(b, m, z, t2, t3) == challenge;
    }

    /// <summary>The <c>di</c> of <c>ComputeComposites</c>, one per element pair.</summary>
    internal static IReadOnlyList<BigInteger> CompositeScalars(P384Point b, IReadOnlyList<P384Point> c, IReadOnlyList<P384Point> d)
    {
        var seed = VoprfContext.Hash(new ByteTranscript()
            .AppendWithLength(b.Serialize())
            .AppendWithLength(VoprfContext.SeedTag)
            .ToArray());
        var scalars = new List<BigInteger>(c.Count);
        for (var index = 0; index < c.Count; index++)
        {
            var transcript = new ByteTranscript()
                .AppendWithLength(seed)
                .AppendUInt16(index)
                .AppendWithLength(c[index].Serialize())
                .AppendWithLength(d[index].Serialize())
                .Append("Composite"u8);
            scalars.Add(VoprfContext.HashToScalar(transcript.ToArray()));
        }

        return scalars;
    }

    /// <summary><c>sum(scalars[i] * points[i])</c>.</summary>
    internal static P384Point Combine(IReadOnlyList<BigInteger> scalars, IReadOnlyList<P384Point> points)
    {
        var sum = P384Point.Identity;
        for (var index = 0; index < points.Count; index++)
        {
            sum = points[index].Multiply(scalars[index]).Add(sum);
        }

        return sum;
    }

    private static BigInteger Challenge(P384Point b, P384Point m, P384Point z, P384Point t2, P384Point t3)
    {
        var transcript = new ByteTranscript()
            .AppendWithLength(b.Serialize())
            .AppendWithLength(m.Serialize())
            .AppendWithLength(z.Serialize())
            .AppendWithLength(t2.Serialize())
            .AppendWithLength(t3.Serialize())
            .Append("Challenge"u8);
        return VoprfContext.HashToScalar(transcript.ToArray());
    }
}
