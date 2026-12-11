namespace Surl.Cryptography.Hpke;

/// <summary>What <see cref="HpkeContext.TryOpen" /> found.</summary>
public enum HpkeOpenResult
{
    /// <summary>The ciphertext authenticated and was decrypted.</summary>
    Opened,

    /// <summary>The ciphertext is shorter than an AEAD tag.</summary>
    CiphertextTooShort,

    /// <summary>The tag did not match: the ciphertext, the additional data or the key is not the sender's.</summary>
    AuthenticationFailed,
}
