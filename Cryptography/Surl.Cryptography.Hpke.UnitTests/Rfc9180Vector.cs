namespace Surl.Cryptography.Hpke;

/// <summary>One RFC 9180 Appendix A base-mode test vector, copied from the RFC.</summary>
public sealed record Rfc9180Vector(
    HpkeAead Aead,
    byte[] Info,
    byte[] PublicKeyEphemeral,
    byte[] PrivateKeyEphemeral,
    byte[] PublicKeyReceiver,
    byte[] PrivateKeyReceiver,
    byte[] Key,
    byte[] BaseNonce,
    byte[] ExporterSecret,
    (int Sequence, byte[] Aad, byte[] Ciphertext)[] Encryptions,
    (byte[] Context, byte[] Value)[] Exports)
{
    internal static readonly byte[] Plaintext = Convert.FromHexString("4265617574792069732074727574682c20747275746820626561757479");

    /// <summary>The vector's KEM; X25519 unless set.</summary>
    public HpkeKem Kem { get; init; } = HpkeKem.DhKemX25519HkdfSha256;

    /// <summary>The vector's KDF; HKDF-SHA256 unless set.</summary>
    public HpkeKdf Kdf { get; init; } = HpkeKdf.HkdfSha256;

    /// <summary>The vector's suite.</summary>
    public HpkeSuite Suite => new(Kem, Kdf, Aead);

    /// <summary>Every base-mode vector the tests replay.</summary>
    internal static Rfc9180Vector[] All => [A11, A21, A31, A41, A51, A61];

    /// <summary>RFC 9180 A.3.1: DHKEM(P-256, HKDF-SHA256), HKDF-SHA256, AES-128-GCM.</summary>
    internal static Rfc9180Vector A31 => Rfc9180AppendixAFile.BaseVector(3);

    /// <summary>RFC 9180 A.4.1: DHKEM(P-256, HKDF-SHA256), HKDF-SHA512, AES-128-GCM.</summary>
    internal static Rfc9180Vector A41 => Rfc9180AppendixAFile.BaseVector(4);

    /// <summary>RFC 9180 A.5.1: DHKEM(P-256, HKDF-SHA256), HKDF-SHA256, ChaCha20Poly1305.</summary>
    internal static Rfc9180Vector A51 => Rfc9180AppendixAFile.BaseVector(5);

    /// <summary>RFC 9180 A.6.1: DHKEM(P-521, HKDF-SHA512), HKDF-SHA512, AES-256-GCM.</summary>
    internal static Rfc9180Vector A61 => Rfc9180AppendixAFile.BaseVector(6);

    /// <summary>RFC 9180 A.1.1: DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, AES-128-GCM.</summary>
    internal static Rfc9180Vector A11 { get; } = new(
        HpkeAead.Aes128Gcm,
        Hex("4f6465206f6e2061204772656369616e2055726e"),
        Hex("37fda3567bdbd628e88668c3c8d7e97d1d1253b6d4ea6d44c150f741f1bf4431"),
        Hex("52c4a758a802cd8b936eceea314432798d5baf2d7e9235dc084ab1b9cfa2f736"),
        Hex("3948cfe0ad1ddb695d780e59077195da6c56506b027329794ab02bca80815c4d"),
        Hex("4612c550263fc8ad58375df3f557aac531d26850903e55a9f23f21d8534e8ac8"),
        Hex("4531685d41d65f03dc48f6b8302c05b0"),
        Hex("56d890e5accaaf011cff4b7d"),
        Hex("45ff1c2e220db587171952c0592d5f5ebe103f1561a2614e38f2ffd47e99e3f8"),
        [
            (0, Hex("436f756e742d30"), Hex("f938558b5d72f1a23810b4be2ab4f84331acc02fc97babc53a52ae8218a355a96d8770ac83d07bea87e13c512a")),
            (1, Hex("436f756e742d31"), Hex("af2d7e9ac9ae7e270f46ba1f975be53c09f8d875bdc8535458c2494e8a6eab251c03d0c22a56b8ca42c2063b84")),
            (2, Hex("436f756e742d32"), Hex("498dfcabd92e8acedc281e85af1cb4e3e31c7dc394a1ca20e173cb72516491588d96a19ad4a683518973dcc180")),
            (4, Hex("436f756e742d34"), Hex("583bd32bc67a5994bb8ceaca813d369bca7b2a42408cddef5e22f880b631215a09fc0012bc69fccaa251c0246d")),
            (255, Hex("436f756e742d323535"), Hex("7175db9717964058640a3a11fb9007941a5d1757fda1a6935c805c21af32505bf106deefec4a49ac38d71c9e0a")),
            (256, Hex("436f756e742d323536"), Hex("957f9800542b0b8891badb026d79cc54597cb2d225b54c00c5238c25d05c30e3fbeda97d2e0e1aba483a2df9f2")),
        ],
        [
            ([], Hex("3853fe2b4035195a573ffc53856e77058e15d9ea064de3e59f4961d0095250ee")),
            (Hex("00"), Hex("2e8f0b54673c7029649d4eb9d5e33bf1872cf76d623ff164ac185da9e88c21a5")),
            (Hex("54657374436f6e74657874"), Hex("e9e43065102c3836401bed8c3c3c75ae46be1639869391d62c61f1ec7af54931")),
        ]);

    /// <summary>RFC 9180 A.2.1: DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, ChaCha20Poly1305.</summary>
    internal static Rfc9180Vector A21 { get; } = new(
        HpkeAead.ChaCha20Poly1305,
        Hex("4f6465206f6e2061204772656369616e2055726e"),
        Hex("1afa08d3dec047a643885163f1180476fa7ddb54c6a8029ea33f95796bf2ac4a"),
        Hex("f4ec9b33b792c372c1d2c2063507b684ef925b8c75a42dbcbf57d63ccd381600"),
        Hex("4310ee97d88cc1f088a5576c77ab0cf5c3ac797f3d95139c6c84b5429c59662a"),
        Hex("8057991eef8f1f1af18f4a9491d16a1ce333f695d4db8e38da75975c4478e0fb"),
        Hex("ad2744de8e17f4ebba575b3f5f5a8fa1f69c2a07f6e7500bc60ca6e3e3ec1c91"),
        Hex("5c4d98150661b848853b547f"),
        Hex("a3b010d4994890e2c6968a36f64470d3c824c8f5029942feb11e7a74b2921922"),
        [
            (0, Hex("436f756e742d30"), Hex("1c5250d8034ec2b784ba2cfd69dbdb8af406cfe3ff938e131f0def8c8b60b4db21993c62ce81883d2dd1b51a28")),
        ],
        [
            ([], Hex("4bbd6243b8bb54cec311fac9df81841b6fd61f56538a775e7c80a9f40160606e")),
            (Hex("00"), Hex("8c1df14732580e5501b00f82b10a1647b40713191b7c1240ac80e2b68808ba69")),
            (Hex("54657374436f6e74657874"), Hex("5acb09211139c43b3090489a9da433e8a30ee7188ba8b0a9a1ccf0c229283e53")),
        ]);

    private static byte[] Hex(string hex) => Convert.FromHexString(hex);
}
