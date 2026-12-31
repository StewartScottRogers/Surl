namespace Surl.Cryptography.Hpke;

/// <summary>
/// A published Diffie-Hellman exchange, for the two KEMs RFC 9180 Appendix A has no vector for: the ephemeral side's
/// private key and <c>enc</c>, the receiver's key pair, and the value both sides reach.
/// </summary>
internal sealed record PublishedKeyExchange(
    HpkeKem Kem,
    byte[] EphemeralPrivateKey,
    byte[] Enc,
    byte[] ReceiverPrivateKey,
    byte[] ReceiverPublicKey,
    byte[] DiffieHellman)
{
    /// <summary>RFC 5903 section 8.2, the 384-bit random ECP group: i, (gix, giy), r, (grx, gry) and girx.</summary>
    public static PublishedKeyExchange P384 { get; } = new(
        HpkeKem.DhKemP384HkdfSha384,
        Hex("099F3C7034D4A2C699884D73A375A67F7624EF7C6B3C0F160647B67414DCE655E35B538041E649EE3FAEF896783AB194"),
        Hex("04"
            + "667842D7D180AC2CDE6F74F37551F55755C7645C20EF73E31634FE72B4C55EE6DE3AC808ACB4BDB4C88732AEE95F41AA"
            + "9482ED1FC0EEB9CAFC4984625CCFC23F65032149E0E144ADA024181535A0F38EEB9FCFF3C2C947DAE69B4C634573A81C"),
        Hex("41CB0779B4BDB85D47846725FBEC3C9430FAB46CC8DC5060855CC9BDA0AA2942E0308312916B8ED2960E4BD55A7448FC"),
        Hex("04"
            + "E558DBEF53EECDE3D3FCCFC1AEA08A89A987475D12FD950D83CFA41732BC509D0D1AC43A0336DEF96FDA41D0774A3571"
            + "DCFBEC7AACF3196472169E838430367F66EEBE3C6E70C416DD5F0C68759DD1FFF83FA40142209DFF5EAAD96DB9E6386C"),
        Hex("11187331C279962D93D604243FD592CB9D0A926F422E47187521287E7156C5C4D603135569B9E9D09CF5D4A270F59746"));

    /// <summary>RFC 7748 section 6.2: a, X448(a, 5), b, X448(b, 5) and K.</summary>
    public static PublishedKeyExchange X448 { get; } = new(
        HpkeKem.DhKemX448HkdfSha512,
        Hex("9a8f4925d1519f5775cf46b04b5800d4ee9ee8bae8bc5565d498c28dd9c9baf574a9419744897391006382a6f127ab1d9ac2d8c0a598726b"),
        Hex("9b08f7cc31b7e3e67d22d5aea121074a273bd2b83de09c63faa73d2c22c5d9bbc836647241d953d40c5b12da88120d53177f80e532c41fa0"),
        Hex("1c306a7ac2a0e2e0990b294470cba339e6453772b075811d8fad0d1d6927c120bb5ee8972b0d3e21374c9c921b09d1b0366f10b65173992d"),
        Hex("3eb7a829b0cd20f5bcfc0b599b6feccf6da4627107bdb0d4f345b43027d8b972fc3e34fb4232a13ca706dcb57aec3dae07bdc1c67bf33609"),
        Hex("07fff4181ac6cc95ec1c16a94a0f74d12da232ce40a77552281d282bb60c0b56fd2464c335543936521c24403085d59a449a5037514a879d"));

    private static byte[] Hex(string hex) => Convert.FromHexString(hex);
}
