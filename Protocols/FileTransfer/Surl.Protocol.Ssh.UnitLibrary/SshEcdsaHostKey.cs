using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Protocol.Ssh;

/// <summary>
/// An ECDSA host key on P-256, P-384 or P-521: an <c>ecdsa-sha2-&lt;curve&gt;</c> blob
/// (<c>string</c> the key type, <c>string</c> the curve's name, <c>string Q</c>) that signs as
/// the same name with the curve's hash, the signature carried as <c>mpint r</c>,
/// <c>mpint s</c> (RFC 5656, sections 3.1 and 3.1.2).
/// </summary>
internal sealed class SshEcdsaHostKey : SshHostKey
{
    private readonly SshNistCurve curve;

    private readonly ECParameters parameters;

    /// <summary>
    /// Creates the host key from a private key.
    /// </summary>
    /// <param name="curve">The key's curve.</param>
    /// <param name="parameters">The private key.</param>
    public SshEcdsaHostKey(SshNistCurve curve, ECParameters parameters)
        : base(KeyTypeOn(curve), Blob(curve, parameters), [KeyTypeOn(curve)])
    {
        this.curve = curve;
        this.parameters = parameters;
    }

    /// <summary>
    /// The key type, and host-key algorithm, of a key on <paramref name="curve"/>.
    /// </summary>
    /// <param name="curve">The curve.</param>
    /// <returns><c>ecdsa-sha2-</c> and the curve's name.</returns>
    public static string KeyTypeOn(SshNistCurve curve) => "ecdsa-sha2-" + curve.Identifier;

    /// <inheritdoc/>
    internal override byte[] SignRaw(string algorithm, byte[] data)
    {
        using var ecdsa = ECDsa.Create(parameters);

        return EncodeSignatureValues(ecdsa.SignData(data, curve.HashAlgorithm, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    /// <summary>
    /// The signature blob's value from the platform's signature: r and s, each an <c>mpint</c>
    /// (RFC 5656, section 3.1.2).
    /// </summary>
    /// <param name="fixedWidthRThenS">r then s, each half of the buffer, padded with zeros to the field's length.</param>
    /// <returns>The two <c>mpint</c>s.</returns>
    internal static byte[] EncodeSignatureValues(ReadOnlySpan<byte> fixedWidthRThenS)
    {
        var half = fixedWidthRThenS.Length / 2;
        var values = new SshWireWriter();
        values.WriteMpint(new BigInteger(fixedWidthRThenS[..half], isUnsigned: true, isBigEndian: true));
        values.WriteMpint(new BigInteger(fixedWidthRThenS[half..], isUnsigned: true, isBigEndian: true));

        return values.ToArray();
    }

    private static byte[] Blob(SshNistCurve curve, ECParameters parameters)
    {
        var blob = new SshWireWriter();
        blob.WriteString(KeyTypeOn(curve));
        blob.WriteString(curve.Identifier);
        blob.WriteString(curve.EncodePoint(parameters.Q));

        return blob.ToArray();
    }
}
