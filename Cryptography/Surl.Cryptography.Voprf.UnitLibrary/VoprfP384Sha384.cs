using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary>
/// The verifiable oblivious pseudorandom function of RFC 9497 (mode VOPRF, 0x01) for the ciphersuite <c>P384-SHA384</c>:
/// key derivation, blind, blind evaluate with its DLEQ proof, finalize, evaluate and proof verification. Every value is bytes
/// (49-byte compressed points, 48-byte scalars, a 96-byte proof); any bad value a peer sends comes back as a
/// <see cref="VoprfStatus" />, never an exception. Not constant-time: use it for tests and stand-in servers.
/// </summary>
public sealed class VoprfP384Sha384
{
    /// <summary>Bytes in a serialized element (<c>Ne</c>).</summary>
    public const int ElementLength = P384Curve.CompressedPointLength;

    /// <summary>Bytes in a serialized scalar (<c>Ns</c>).</summary>
    public const int ScalarLength = P384Curve.FieldLength;

    /// <summary>Bytes in a proof: two scalars.</summary>
    public const int ProofLength = 2 * ScalarLength;

    /// <summary>Bytes in an output (<c>Nh</c>).</summary>
    public const int OutputLength = 48;

    /// <summary>Bytes in the seed <c>DeriveKeyPair</c> takes.</summary>
    public const int SeedLength = 32;

    private readonly IRandomByteSource _random;

    /// <summary>Creates the suite.</summary>
    /// <param name="random">Where blinds, proof scalars and generated keys come from: <see cref="SystemRandomByteSource" /> in production, <see cref="SeededRandomByteSource" /> in a test.</param>
    public VoprfP384Sha384(IRandomByteSource random)
    {
        ArgumentNullException.ThrowIfNull(random);
        _random = random;
    }

    /// <summary><c>GenerateKeyPair</c>: a random secret key and its public key.</summary>
    public VoprfKeyPair GenerateKeyPair() => KeyPairOf(P384Scalar.RandomNonZero(_random));

    /// <summary>The key pair of a secret key already held (a key file, a seed's derivation): the public key is <c>skS * G</c>.</summary>
    /// <param name="secretKey"><c>skS</c>: 48 bytes, big-endian, in 1 to n-1.</param>
    /// <returns>The key pair, or <see cref="VoprfStatus.InvalidScalar" />.</returns>
    public static VoprfResult<VoprfKeyPair> KeyPairFromSecretKey(ReadOnlySpan<byte> secretKey) =>
        P384Scalar.TryDeserializeNonZero(secretKey, out var scalar)
            ? VoprfResult<VoprfKeyPair>.Ok(KeyPairOf(scalar))
            : VoprfResult<VoprfKeyPair>.Fail(VoprfStatus.InvalidScalar);

    /// <summary><c>DeriveKeyPair</c> (RFC 9497 section 3.2.1): the key pair a seed and info string always give.</summary>
    /// <param name="seed">32 bytes from a cryptographic random source.</param>
    /// <param name="info">Public application info, up to 65535 bytes.</param>
    public VoprfResult<VoprfKeyPair> DeriveKeyPair(ReadOnlySpan<byte> seed, ReadOnlySpan<byte> info)
    {
        if (seed.Length != SeedLength || info.Length > ushort.MaxValue)
        {
            return VoprfResult<VoprfKeyPair>.Fail(VoprfStatus.InvalidInput);
        }

        var deriveInput = new ByteTranscript().Append(seed).AppendWithLength(info).ToArray();
        return DeriveKeyPairFrom(counter =>
            P384HashToCurve.HashToScalar([.. deriveInput, (byte)counter], VoprfContext.DeriveKeyPairTag));
    }

    /// <summary><c>Blind</c> with a freshly drawn blind scalar.</summary>
    /// <param name="input">The client's private input, up to 65535 bytes.</param>
    public VoprfResult<VoprfBlinding> Blind(ReadOnlySpan<byte> input) => BlindWith(input, P384Scalar.RandomNonZero(_random));

    /// <summary><c>Blind</c> with a chosen blind scalar, as a test that replays a vector needs.</summary>
    /// <param name="input">The client's private input, up to 65535 bytes.</param>
    /// <param name="blind">The blind: 48 bytes, big-endian, in 1 to n-1.</param>
    public VoprfResult<VoprfBlinding> Blind(ReadOnlySpan<byte> input, ReadOnlySpan<byte> blind) =>
        P384Scalar.TryDeserializeNonZero(blind, out var scalar)
            ? BlindWith(input, scalar)
            : VoprfResult<VoprfBlinding>.Fail(VoprfStatus.InvalidScalar);

    /// <summary><c>BlindEvaluate</c> for a batch (RFC 9497 section 3.3.2), the proof's random scalar drawn from the source.</summary>
    /// <param name="secretKey"><c>skS</c>, 48 bytes.</param>
    /// <param name="publicKey"><c>pkS</c>, 49 bytes.</param>
    /// <param name="blindedElements">One to 65535 blinded elements of 49 bytes.</param>
    public VoprfResult<VoprfEvaluation> BlindEvaluate(
        ReadOnlySpan<byte> secretKey,
        ReadOnlySpan<byte> publicKey,
        IReadOnlyList<byte[]> blindedElements) =>
        BlindEvaluateWith(secretKey, publicKey, blindedElements, P384Scalar.RandomNonZero(_random));

    /// <summary><c>BlindEvaluate</c> with a chosen proof random scalar, as a test that replays a vector needs.</summary>
    /// <param name="secretKey"><c>skS</c>, 48 bytes.</param>
    /// <param name="publicKey"><c>pkS</c>, 49 bytes.</param>
    /// <param name="blindedElements">One to 65535 blinded elements of 49 bytes.</param>
    /// <param name="proofRandomScalar">The scalar <c>r</c> of <c>GenerateProof</c>: 48 bytes, in 1 to n-1.</param>
    public VoprfResult<VoprfEvaluation> BlindEvaluate(
        ReadOnlySpan<byte> secretKey,
        ReadOnlySpan<byte> publicKey,
        IReadOnlyList<byte[]> blindedElements,
        ReadOnlySpan<byte> proofRandomScalar) =>
        P384Scalar.TryDeserializeNonZero(proofRandomScalar, out var scalar)
            ? BlindEvaluateWith(secretKey, publicKey, blindedElements, scalar)
            : VoprfResult<VoprfEvaluation>.Fail(VoprfStatus.InvalidScalar);

    /// <summary><c>VerifyProof</c>: whether the proof shows each evaluated element is the blinded element times the key behind the public key.</summary>
    /// <param name="publicKey"><c>pkS</c>, 49 bytes.</param>
    /// <param name="blindedElements">The blinded elements the client sent.</param>
    /// <param name="evaluatedElements">The evaluated elements the server answered, as many as the blinded ones.</param>
    /// <param name="proof">The 96-byte proof.</param>
    /// <returns><see cref="VoprfStatus.Success" /> when the proof verifies, else the reason it does not.</returns>
    public VoprfStatus VerifyProof(
        ReadOnlySpan<byte> publicKey,
        IReadOnlyList<byte[]> blindedElements,
        IReadOnlyList<byte[]> evaluatedElements,
        ReadOnlySpan<byte> proof)
    {
        var batch = ParseBatch(blindedElements, evaluatedElements);
        if (!batch.IsSuccess)
        {
            return batch.Status;
        }

        if (!P384Point.TryDeserialize(publicKey, out var publicPoint))
        {
            return VoprfStatus.InvalidElement;
        }

        if (!TryReadProof(proof, out var challenge, out var response))
        {
            return VoprfStatus.InvalidProof;
        }

        var verified = DleqProof.Verify(P384Point.Generator, publicPoint, batch.Value.Blinded, batch.Value.Evaluated, challenge, response);
        return verified ? VoprfStatus.Success : VoprfStatus.ProofNotVerified;
    }

    /// <summary><c>Finalize</c> for one element (RFC 9497 section 3.3.2): verifies the proof, then unblinds and hashes.</summary>
    /// <param name="input">The client's private input.</param>
    /// <param name="blind">The blind from <see cref="Blind(ReadOnlySpan{byte})" />.</param>
    /// <param name="evaluatedElement">The server's evaluated element.</param>
    /// <param name="blindedElement">The blinded element the client sent.</param>
    /// <param name="publicKey"><c>pkS</c>.</param>
    /// <param name="proof">The server's proof.</param>
    /// <returns>The 48-byte output, or the reason there is none.</returns>
    public VoprfResult<byte[]> Finalize(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<byte> blind,
        byte[] evaluatedElement,
        byte[] blindedElement,
        ReadOnlySpan<byte> publicKey,
        ReadOnlySpan<byte> proof)
    {
        var status = VerifyProof(publicKey, [blindedElement], [evaluatedElement], proof);
        return status == VoprfStatus.Success
            ? ComputeOutput(input, blind, evaluatedElement)
            : VoprfResult<byte[]>.Fail(status);
    }

    /// <summary>
    /// The unblind-and-hash half of <c>Finalize</c>, for an element of a batch whose proof <see cref="VerifyProof" /> has already
    /// accepted. It does not check any proof.
    /// </summary>
    /// <param name="input">The client's private input.</param>
    /// <param name="blind">The blind.</param>
    /// <param name="evaluatedElement">The server's evaluated element.</param>
    public VoprfResult<byte[]> ComputeOutput(ReadOnlySpan<byte> input, ReadOnlySpan<byte> blind, ReadOnlySpan<byte> evaluatedElement)
    {
        if (input.Length > ushort.MaxValue)
        {
            return VoprfResult<byte[]>.Fail(VoprfStatus.InvalidInput);
        }

        if (!P384Scalar.TryDeserializeNonZero(blind, out var blindScalar))
        {
            return VoprfResult<byte[]>.Fail(VoprfStatus.InvalidScalar);
        }

        return P384Point.TryDeserialize(evaluatedElement, out var evaluated)
            ? OutputOf(input, evaluated.Multiply(P384Scalar.Invert(blindScalar)))
            : VoprfResult<byte[]>.Fail(VoprfStatus.InvalidElement);
    }

    /// <summary><c>Evaluate</c>: the output for an input, by a holder of both the secret key and the input.</summary>
    /// <param name="secretKey"><c>skS</c>, 48 bytes.</param>
    /// <param name="input">The private input.</param>
    public VoprfResult<byte[]> Evaluate(ReadOnlySpan<byte> secretKey, ReadOnlySpan<byte> input)
    {
        if (!P384Scalar.TryDeserializeNonZero(secretKey, out var key))
        {
            return VoprfResult<byte[]>.Fail(VoprfStatus.InvalidScalar);
        }

        var element = HashInputToElement(input);
        return element.IsSuccess ? OutputOf(input, element.Value.Multiply(key)) : VoprfResult<byte[]>.Fail(element.Status);
    }

    /// <summary>Tries counters 0 to 255 and keeps the first non-zero scalar, as <c>DeriveKeyPair</c> does.</summary>
    internal static VoprfResult<VoprfKeyPair> DeriveKeyPairFrom(Func<int, BigInteger> scalarForCounter)
    {
        for (var counter = 0; counter <= byte.MaxValue; counter++)
        {
            var secret = scalarForCounter(counter);
            if (!secret.IsZero)
            {
                return VoprfResult<VoprfKeyPair>.Ok(KeyPairOf(secret));
            }
        }

        return VoprfResult<VoprfKeyPair>.Fail(VoprfStatus.KeyDerivationFailed);
    }

    /// <summary><c>HashToGroup(input)</c>, refusing an over-long input and the identity.</summary>
    internal static VoprfResult<P384Point> HashInputToElement(ReadOnlySpan<byte> input) =>
        input.Length > ushort.MaxValue
            ? VoprfResult<P384Point>.Fail(VoprfStatus.InvalidInput)
            : RequireNotIdentity(P384HashToCurve.HashToCurve(input, VoprfContext.HashToGroupTag));

    /// <summary>The point, or <see cref="VoprfStatus.InvalidInput" /> when it is the identity.</summary>
    internal static VoprfResult<P384Point> RequireNotIdentity(P384Point point) =>
        point.IsIdentity ? VoprfResult<P384Point>.Fail(VoprfStatus.InvalidInput) : VoprfResult<P384Point>.Ok(point);

    private static VoprfKeyPair KeyPairOf(BigInteger secret) =>
        new(P384Scalar.Serialize(secret), P384Point.Generator.Multiply(secret).Serialize());

    private static VoprfResult<VoprfBlinding> BlindWith(ReadOnlySpan<byte> input, BigInteger blind)
    {
        var element = HashInputToElement(input);
        return element.IsSuccess
            ? VoprfResult<VoprfBlinding>.Ok(new VoprfBlinding(P384Scalar.Serialize(blind), element.Value.Multiply(blind).Serialize()))
            : VoprfResult<VoprfBlinding>.Fail(element.Status);
    }

    private static VoprfResult<VoprfEvaluation> BlindEvaluateWith(
        ReadOnlySpan<byte> secretKey,
        ReadOnlySpan<byte> publicKey,
        IReadOnlyList<byte[]> blindedElements,
        BigInteger proofRandomScalar)
    {
        if (!P384Scalar.TryDeserializeNonZero(secretKey, out var key))
        {
            return VoprfResult<VoprfEvaluation>.Fail(VoprfStatus.InvalidScalar);
        }

        var blinded = ParseElements(blindedElements);
        if (!blinded.IsSuccess)
        {
            return VoprfResult<VoprfEvaluation>.Fail(blinded.Status);
        }

        return P384Point.TryDeserialize(publicKey, out var publicPoint)
            ? VoprfResult<VoprfEvaluation>.Ok(EvaluateAndProve(key, publicPoint, blinded.Value, proofRandomScalar))
            : VoprfResult<VoprfEvaluation>.Fail(VoprfStatus.InvalidElement);
    }

    private static VoprfEvaluation EvaluateAndProve(BigInteger key, P384Point publicPoint, P384Point[] blinded, BigInteger proofRandomScalar)
    {
        var evaluated = blinded.Select(point => point.Multiply(key)).ToArray();
        var (challenge, response) = DleqProof.Generate(key, P384Point.Generator, publicPoint, blinded, evaluated, proofRandomScalar);
        byte[] proof = [.. P384Scalar.Serialize(challenge), .. P384Scalar.Serialize(response)];
        return new VoprfEvaluation([.. evaluated.Select(point => point.Serialize())], proof);
    }

    private static VoprfResult<byte[]> OutputOf(ReadOnlySpan<byte> input, P384Point unblinded)
    {
        var hashInput = new ByteTranscript()
            .AppendWithLength(input)
            .AppendWithLength(unblinded.Serialize())
            .Append("Finalize"u8)
            .ToArray();
        return VoprfResult<byte[]>.Ok(VoprfContext.Hash(hashInput));
    }

    private static VoprfResult<P384Point[]> ParseElements(IReadOnlyList<byte[]> encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        if (encoded.Count is < 1 or > ushort.MaxValue)
        {
            return VoprfResult<P384Point[]>.Fail(VoprfStatus.InvalidInput);
        }

        var points = new P384Point[encoded.Count];
        for (var index = 0; index < points.Length; index++)
        {
            if (!P384Point.TryDeserialize(encoded[index].AsSpan(), out var point))
            {
                return VoprfResult<P384Point[]>.Fail(VoprfStatus.InvalidElement);
            }

            points[index] = point;
        }

        return VoprfResult<P384Point[]>.Ok(points);
    }

    private static VoprfResult<ParsedBatch> ParseBatch(IReadOnlyList<byte[]> blindedElements, IReadOnlyList<byte[]> evaluatedElements)
    {
        var blinded = ParseElements(blindedElements);
        var evaluated = ParseElements(evaluatedElements);
        if (!blinded.IsSuccess || !evaluated.IsSuccess)
        {
            return VoprfResult<ParsedBatch>.Fail(blinded.IsSuccess ? evaluated.Status : blinded.Status);
        }

        return blinded.Value.Length == evaluated.Value.Length
            ? VoprfResult<ParsedBatch>.Ok(new ParsedBatch(blinded.Value, evaluated.Value))
            : VoprfResult<ParsedBatch>.Fail(VoprfStatus.InvalidInput);
    }

    private static bool TryReadProof(ReadOnlySpan<byte> proof, out BigInteger challenge, out BigInteger response)
    {
        challenge = BigInteger.Zero;
        response = BigInteger.Zero;
        return proof.Length == ProofLength
            && P384Scalar.TryDeserialize(proof[..ScalarLength], out challenge)
            && P384Scalar.TryDeserialize(proof[ScalarLength..], out response);
    }

    private sealed class ParsedBatch(P384Point[] blinded, P384Point[] evaluated)
    {
        internal P384Point[] Blinded { get; } = blinded;

        internal P384Point[] Evaluated { get; } = evaluated;
    }
}
