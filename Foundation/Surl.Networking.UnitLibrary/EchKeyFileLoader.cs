using System.Formats.Asn1;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Networking;

/// <summary>
/// Reads an <c>--ech-key</c> file (RFC 9934; ADR-0240 decision 2): a PKCS #8 <c>PRIVATE KEY</c> block holding an X25519,
/// X448, P-256, P-384 or P-521 key, then an <c>ECHCONFIG</c> block holding an <c>ECHConfigList</c>. Every failure is a
/// <see cref="TlsFileLoadException"/> with <see cref="TlsFileLoadFailure.EchKeyUnusable"/>, whose message never holds
/// key material.
/// </summary>
public static class EchKeyFileLoader
{
    private const string PrivateKeyLabel = "PRIVATE KEY";
    private const string EchConfigLabel = "ECHCONFIG";
    private const string X25519Oid = "1.3.101.110";
    private const string X448Oid = "1.3.101.111";
    private const string EcPublicKeyOid = "1.2.840.10045.2.1";

    /// <summary>Loads the configurations the file's key serves.</summary>
    /// <param name="path">The <c>--ech-key</c> file.</param>
    /// <param name="readFile">Reads a file's bytes; <see langword="null"/> reads the disk.</param>
    /// <returns>
    /// The file's configurations of version <c>0xfe0d</c> whose <c>kem_id</c> is the DHKEM of the file key's curve and
    /// whose public key is that key's, at least one, in the file's order, each with that key.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="TlsFileLoadException">
    /// The file cannot be read, is not in the format, has no configuration for its key, or one of those lists a cipher
    /// suite whose KDF or AEAD Surl does not implement.
    /// </exception>
    public static IReadOnlyList<EchServerKey> Load(string path, Func<string, byte[]>? readFile = null)
    {
        ArgumentNullException.ThrowIfNull(path);

        var fileBytes = TlsFileReading.ReadAllBytes(path, TlsFileLoadFailure.EchKeyUnusable, "--ech-key", readFile);
        var blocks = TlsFileReading.PemBlocksIn(fileBytes);

        if (blocks is not [{ Label: PrivateKeyLabel } keyBlock, { Label: EchConfigLabel } listBlock])
        {
            throw Unusable($"'{path}' is not one PEM PRIVATE KEY block followed by one ECHCONFIG block.", null);
        }

        var (keyPair, privateKey) = KeyIn(keyBlock.Der, path);
        var served = ConfigurationsIn(listBlock.Der, path).Where(config => IsFor(config, keyPair)).ToList();

        if (served.Count == 0)
        {
            throw Unusable($"'{path}' holds no version 0xfe0d configuration for its private key.", null);
        }

        if (!served.All(config => config.Contents!.CipherSuites.All(suite => HpkeSuite.CanSealWith(suite.KdfId, suite.AeadId))))
        {
            throw Unusable($"'{path}' lists a cipher suite Surl cannot open.", null);
        }

        return [.. served.Select(config => new EchServerKey(config, privateKey))];
    }

    private static (HpkeKeyPair KeyPair, byte[] PrivateKey) KeyIn(byte[] pkcs8, string path)
    {
        try
        {
            var document = new AsnReader(pkcs8, AsnEncodingRules.DER);
            var privateKeyInfo = document.ReadSequence();
            document.ThrowIfNotEmpty();
            privateKeyInfo.ReadInteger();
            var algorithm = privateKeyInfo.ReadSequence();
            var identifier = algorithm.ReadObjectIdentifier();
            var curve = identifier == EcPublicKeyOid ? algorithm.ReadObjectIdentifier() : null;
            algorithm.ThrowIfNotEmpty();
            var wrapped = new AsnReader(privateKeyInfo.ReadOctetString(), AsnEncodingRules.DER);
            var kem = KemOf(identifier, curve)
                ?? throw Unusable($"'{path}' holds a private key that is not an X25519, X448, P-256, P-384 or P-521 key.", null);
            var privateKey = curve is null ? wrapped.ReadOctetString() : EcScalarIn(wrapped, HpkeKeyPair.PrivateKeySize(kem));
            wrapped.ThrowIfNotEmpty();

            return (new HpkeKeyPair(kem, privateKey), privateKey);
        }
        catch (Exception exception) when (exception is AsnContentException or ArgumentException)
        {
            // An ArgumentException is HpkeKeyPair's refusal of the key's length or range.
            throw Unusable($"'{path}' holds a PRIVATE KEY block that is not a PKCS #8 private key Surl can serve.", exception);
        }
    }

    private static HpkeKem? KemOf(string algorithm, string? curve) => (algorithm, curve) switch
    {
        (X25519Oid, _) => HpkeKem.DhKemX25519HkdfSha256,
        (X448Oid, _) => HpkeKem.DhKemX448HkdfSha512,
        (_, "1.2.840.10045.3.1.7") => HpkeKem.DhKemP256HkdfSha256,
        (_, "1.3.132.0.34") => HpkeKem.DhKemP384HkdfSha384,
        (_, "1.3.132.0.35") => HpkeKem.DhKemP521HkdfSha512,
        _ => null,
    };

    /// <summary>
    /// The scalar of an ECPrivateKey (RFC 5915), left-padded to <paramref name="size"/> for a writer that dropped its
    /// leading zeros. The optional parameters and public key after it are not read: the public key is derived.
    /// </summary>
    private static byte[] EcScalarIn(AsnReader wrapped, int size)
    {
        var ecPrivateKey = wrapped.ReadSequence();
        ecPrivateKey.ReadInteger();
        var scalar = ecPrivateKey.ReadOctetString();

        return scalar.Length < size ? [.. new byte[size - scalar.Length], .. scalar] : scalar;
    }

    private static IReadOnlyList<EchConfig> ConfigurationsIn(byte[] list, string path)
    {
        try
        {
            return EchConfigList.Read(list);
        }
        catch (TlsAlertException exception)
        {
            throw Unusable($"'{path}' holds a malformed ECHConfigList.", exception);
        }
    }

    private static bool IsFor(EchConfig config, HpkeKeyPair keyPair) =>
        config.Contents is { } contents
        && contents.KemId == (ushort)keyPair.Kem
        && contents.PublicKey.Span.SequenceEqual(keyPair.PublicKey.Span);

    private static TlsFileLoadException Unusable(string message, Exception? innerException) =>
        new(TlsFileLoadFailure.EchKeyUnusable, message, innerException);
}
