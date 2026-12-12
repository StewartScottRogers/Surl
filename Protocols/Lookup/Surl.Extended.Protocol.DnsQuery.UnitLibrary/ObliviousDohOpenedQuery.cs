using Surl.Cryptography.Hpke;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>An opened query: the result, the DNS message when it opened, and what sealing its response needs.</summary>
public sealed class ObliviousDohOpenedQuery
{
    internal ObliviousDohOpenedQuery(
        ObliviousDohOpenResult result, byte[] dnsMessage, byte[] plaintext, HpkeContext? context)
    {
        Result = result;
        DnsMessage = dnsMessage;
        Plaintext = plaintext;
        Context = context;
    }

    /// <summary>What was found.</summary>
    public ObliviousDohOpenResult Result { get; }

    /// <summary>The DNS query message; empty unless <see cref="Result" /> is <see cref="ObliviousDohOpenResult.Opened" />.</summary>
    public byte[] DnsMessage { get; }

    /// <summary>The whole decrypted <c>ObliviousDoHMessagePlaintext</c> (<c>Q_plain</c>), which salts the response key.</summary>
    internal byte[] Plaintext { get; }

    internal HpkeContext? Context { get; }
}
