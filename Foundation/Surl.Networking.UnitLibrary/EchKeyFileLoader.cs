using System.Formats.Asn1;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Networking;

/// <summary>
/// Reads an <c>--ech-key</c> file (RFC 9934; ADR-0240 decision 2): a PKCS #8 <c>PRIVATE KEY</c> block holding an X25519
/// key, then an <c>ECHCONFIG</c> block holding an <c>ECHConfigList</c>. Every failure is a
/// <see cref="TlsFileLoadException"/> with <see cref="TlsFileLoadFailure.EchKeyUnusable"/>, whose message never holds
/// key material.
/// </summary>
public static class EchKeyFileLoader
{
    private const string PrivateKeyLabel = "PRIVATE KEY";
    private const string EchConfigLabel = "ECHCONFIG";
    private const string X25519Oid = "1.3.101.110";
    private const ushort X25519KemId = 0x0020;
    private const ushort HkdfSha256 = 0x0001;

    /// <summary>Loads the configurations the file's key serves.</summary>
    /// <param name="path">The <c>--ech-key</c> file.</param>
    /// <param name="readFile">Reads a file's bytes; <see langword="null"/> reads the disk.</param>
    /// <returns>
    /// The file's configurations of version <c>0xfe0d</c> whose <c>kem_id</c> is DHKEM(X25519, HKDF-SHA256) and whose
    /// public key is the file key's, at least one, in the file's order, each with that key.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="TlsFileLoadException">
    /// The file cannot be read, is not in the format, has no configuration for its key, or one of those lists a cipher
    /// suite other than HKDF-SHA256 with AES-128-GCM or ChaCha20-Poly1305.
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

        var privateKey = X25519PrivateKeyIn(keyBlock.Der, path);
        var publicKey = HpkeBaseMode.ComputePublicKey(privateKey);
        var served = ConfigurationsIn(listBlock.Der, path).Where(config => IsFor(config, publicKey)).ToList();

        if (served.Count == 0)
        {
            throw Unusable($"'{path}' holds no version 0xfe0d configuration for its X25519 key.", null);
        }

        if (!served.All(config => config.Contents!.CipherSuites.All(CanOpen)))
        {
            throw Unusable($"'{path}' lists a cipher suite Surl cannot open.", null);
        }

        return [.. served.Select(config => new EchServerKey(config, privateKey))];
    }

    private static byte[] X25519PrivateKeyIn(byte[] pkcs8, string path)
    {
        try
        {
            var document = new AsnReader(pkcs8, AsnEncodingRules.DER);
            var privateKeyInfo = document.ReadSequence();
            document.ThrowIfNotEmpty();
            privateKeyInfo.ReadInteger();
            var algorithm = privateKeyInfo.ReadSequence();
            var identifier = algorithm.ReadObjectIdentifier();
            algorithm.ThrowIfNotEmpty();
            var wrapped = new AsnReader(privateKeyInfo.ReadOctetString(), AsnEncodingRules.DER);
            var privateKey = wrapped.ReadOctetString();
            wrapped.ThrowIfNotEmpty();

            return identifier == X25519Oid && privateKey.Length == HpkeBaseMode.KeySize
                ? privateKey
                : throw Unusable($"'{path}' holds a private key that is not an X25519 key.", null);
        }
        catch (AsnContentException exception)
        {
            throw Unusable($"'{path}' holds a PRIVATE KEY block that is not a PKCS #8 X25519 key.", exception);
        }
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

    private static bool IsFor(EchConfig config, byte[] publicKey) =>
        config.Contents is { KemId: X25519KemId } contents && contents.PublicKey.Span.SequenceEqual(publicKey);

    private static bool CanOpen(EchCipherSuite suite) =>
        suite.KdfId == HkdfSha256 && (HpkeAead)suite.AeadId is HpkeAead.Aes128Gcm or HpkeAead.ChaCha20Poly1305;

    private static TlsFileLoadException Unusable(string message, Exception? innerException) =>
        new(TlsFileLoadFailure.EchKeyUnusable, message, innerException);
}
