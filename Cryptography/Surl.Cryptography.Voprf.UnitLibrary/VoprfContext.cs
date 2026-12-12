using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.Voprf;

/// <summary>
/// The context string of RFC 9497 section 3.1 for mode VOPRF (0x01) and suite <c>P384-SHA384</c>, the domain separation tags
/// built from it, and the hashes that use them.
/// </summary>
internal static class VoprfContext
{
    /// <summary><c>"OPRFV1-" || I2OSP(0x01, 1) || "-P384-SHA384"</c>.</summary>
    private static byte[] ContextString => [.. "OPRFV1-"u8, 0x01, .. "-P384-SHA384"u8];

    /// <summary>The domain separation tag of <c>HashToGroup</c>: <c>"HashToGroup-" || contextString</c>.</summary>
    internal static byte[] HashToGroupTag => [.. "HashToGroup-"u8, .. ContextString];

    /// <summary>The domain separation tag of <c>HashToScalar</c>: <c>"HashToScalar-" || contextString</c>.</summary>
    internal static byte[] HashToScalarTag => [.. "HashToScalar-"u8, .. ContextString];

    /// <summary>The tag of <c>DeriveKeyPair</c>'s hash to scalar: <c>"DeriveKeyPair" || contextString</c> (no hyphen, as the RFC writes it).</summary>
    internal static byte[] DeriveKeyPairTag => [.. "DeriveKeyPair"u8, .. ContextString];

    /// <summary>The seed tag of the DLEQ composites: <c>"Seed-" || contextString</c>.</summary>
    internal static byte[] SeedTag => [.. "Seed-"u8, .. ContextString];

    /// <summary>The suite's hash, SHA-384.</summary>
    internal static byte[] Hash(ReadOnlySpan<byte> data) => SHA384.HashData(data);

    /// <summary><c>G.HashToScalar(data)</c> with the standard tag.</summary>
    internal static BigInteger HashToScalar(ReadOnlySpan<byte> data) => P384HashToCurve.HashToScalar(data, HashToScalarTag);
}
