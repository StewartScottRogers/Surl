namespace Surl.Cryptography.Voprf;

/// <summary>How a VOPRF operation ended. Every bad value a peer can send has a name here; none throws.</summary>
public enum VoprfStatus
{
    /// <summary>The operation completed.</summary>
    Success = 0,

    /// <summary>A group element is not 49 bytes of a compressed point, its x is not below the field prime, it is not on the curve, or it is the identity (RFC 9497 <c>DeserializeError</c>).</summary>
    InvalidElement,

    /// <summary>A scalar is not 48 bytes, is not below the group order, or is zero where a secret or blind may not be.</summary>
    InvalidScalar,

    /// <summary>An argument is out of range: an input or info over 65535 bytes, a seed that is not 32 bytes, an empty or over-long batch, batches of unequal length, or an input that hashes to the identity (RFC 9497 <c>InvalidInputError</c>).</summary>
    InvalidInput,

    /// <summary>A proof is not 96 bytes or holds a scalar not below the group order.</summary>
    InvalidProof,

    /// <summary>A proof is well formed but does not show that the evaluated elements come from the key (RFC 9497 <c>VerifyError</c>).</summary>
    ProofNotVerified,

    /// <summary>No non-zero key came out of 256 counter values (RFC 9497 <c>DeriveKeyPairError</c>).</summary>
    KeyDerivationFailed,
}
