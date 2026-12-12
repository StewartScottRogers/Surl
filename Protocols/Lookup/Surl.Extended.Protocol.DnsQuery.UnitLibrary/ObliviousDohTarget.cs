using System.Security.Cryptography;
using Surl.Cryptography.Hpke;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// An Oblivious DoH target's cryptography (RFC 9230 sections 6 and 8): it publishes its configuration, opens a query and seals
/// the response, for the one suite of <see cref="ObliviousDohConfigs" />. It answers nothing and reads no zone; a caller
/// opens a query, answers the DNS message and seals what it answered. Results are named, never exceptions.
/// </summary>
public sealed class ObliviousDohTarget
{
    private const int ResponseNonceSize = 16;

    private const int AeadKeySize = 16;

    private const int AeadNonceSize = 12;

    private const int TagSize = 16;

    private readonly byte[] privateKey;

    private readonly IObliviousDohRandom random;

    /// <summary>Creates a target with a private key and the source of its response nonces.</summary>
    /// <param name="privateKey">An X25519 private key, 32 bytes.</param>
    /// <param name="random">Where <c>resp_nonce</c> comes from.</param>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public ObliviousDohTarget(byte[] privateKey, IObliviousDohRandom random)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        ArgumentNullException.ThrowIfNull(random);
        this.privateKey = (byte[])privateKey.Clone();
        this.random = random;
        byte[] publicKey = HpkeBaseMode.ComputePublicKey(privateKey);
        Configs = ObliviousDohConfigs.Write(publicKey);
        KeyId = ObliviousDohConfigs.ComputeKeyId(ObliviousDohConfigs.WriteContents(publicKey));
    }

    /// <summary>The <c>ObliviousDoHConfigs</c> to serve.</summary>
    public byte[] Configs { get; }

    /// <summary>The key id a query must carry.</summary>
    public byte[] KeyId { get; }

    /// <summary>Opens a query message body.</summary>
    /// <param name="body">The request body, an <c>ObliviousDoHMessage</c>.</param>
    /// <returns>The result and, when it opened, the DNS message.</returns>
    public ObliviousDohOpenedQuery Open(ReadOnlySpan<byte> body)
    {
        if (!ObliviousDohMessage.TryRead(body, out ObliviousDohMessage message))
        {
            return Refused(ObliviousDohOpenResult.OpenFailed);
        }

        if (message.MessageType != ObliviousDohMessage.QueryType)
        {
            return Refused(ObliviousDohOpenResult.WrongMessageType);
        }

        if (!message.KeyId.AsSpan().SequenceEqual(KeyId))
        {
            return Refused(ObliviousDohOpenResult.UnknownKeyId);
        }

        return OpenEncrypted(message);
    }

    /// <summary>Seals the response to an opened query (RFC 9230 section 6.2).</summary>
    /// <param name="query">A query that <see cref="Open" /> opened.</param>
    /// <param name="dnsResponse">The DNS response message.</param>
    /// <returns>The <c>ObliviousDoHMessage</c> of type 0x02 to answer with.</returns>
    /// <exception cref="InvalidOperationException">The query did not open, or the response is empty or over 65 535 bytes.</exception>
    public byte[] SealResponse(ObliviousDohOpenedQuery query, ReadOnlySpan<byte> dnsResponse)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Context is null || dnsResponse.Length is 0 or > ushort.MaxValue)
        {
            throw new InvalidOperationException("Only an opened query is answered, with a DNS message of 1 to 65535 bytes.");
        }

        byte[] responseNonce = random.NextBytes(ObliviousDohRandomKind.ResponseNonce, ResponseNonceSize);
        byte[] secret = query.Context.Export("odoh response"u8, AeadKeySize);
        byte[] salt = [.. query.Plaintext, (byte)(responseNonce.Length >> 8), (byte)responseNonce.Length, .. responseNonce];
        byte[] key = ObliviousDohConfigs.Hkdf(secret, salt, "odoh key"u8, AeadKeySize);
        byte[] nonce = ObliviousDohConfigs.Hkdf(secret, salt, "odoh nonce"u8, AeadNonceSize);
        byte[] aad = [ObliviousDohMessage.ResponseType, (byte)(responseNonce.Length >> 8), (byte)responseNonce.Length, .. responseNonce];
        byte[] plaintext = ObliviousDohPlaintext.WritePadded(dnsResponse);
        byte[] encrypted = new byte[plaintext.Length + TagSize];
        using AesGcm aes = new(key, TagSize);
        aes.Encrypt(nonce, plaintext, encrypted.AsSpan(0, plaintext.Length), encrypted.AsSpan(plaintext.Length), aad);
        return new ObliviousDohMessage(ObliviousDohMessage.ResponseType, responseNonce, encrypted).Write();
    }

    private static ObliviousDohOpenedQuery Refused(ObliviousDohOpenResult result) => new(result, [], [], null);

    private ObliviousDohOpenedQuery OpenEncrypted(ObliviousDohMessage message)
    {
        byte[] encrypted = message.EncryptedMessage;
        if (encrypted.Length < HpkeBaseMode.KeySize + TagSize)
        {
            return Refused(ObliviousDohOpenResult.OpenFailed);
        }

        byte[] aad = [ObliviousDohMessage.QueryType, (byte)(KeyId.Length >> 8), (byte)KeyId.Length, .. KeyId];
        HpkeContext context;
        try
        {
            context = HpkeBaseMode.SetupBaseR(encrypted.AsSpan(0, HpkeBaseMode.KeySize), privateKey, "odoh query"u8, HpkeAead.Aes128Gcm);
        }
        catch (CryptographicException)
        {
            return Refused(ObliviousDohOpenResult.OpenFailed);
        }

        if (context.TryOpen(aad, encrypted.AsSpan(HpkeBaseMode.KeySize), out byte[] plaintext) != HpkeOpenResult.Opened)
        {
            return Refused(ObliviousDohOpenResult.OpenFailed);
        }

        return ReadPlaintext(plaintext, context);
    }

    private static ObliviousDohOpenedQuery ReadPlaintext(byte[] plaintext, HpkeContext context)
    {
        ObliviousDohOpenResult result = ObliviousDohPlaintext.TryRead(plaintext, out byte[] dnsMessage);
        if (result == ObliviousDohOpenResult.Opened && DnsMessageReader.Read(dnsMessage).Fault != DnsReadFault.None)
        {
            result = ObliviousDohOpenResult.MalformedDnsMessage;
        }

        return result == ObliviousDohOpenResult.Opened
            ? new ObliviousDohOpenedQuery(result, dnsMessage, plaintext, context)
            : Refused(result);
    }
}
