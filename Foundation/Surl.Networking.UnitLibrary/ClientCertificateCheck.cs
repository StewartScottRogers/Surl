using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// The client-certificate check of one handshake: answers as <see cref="ClientCertificateVerifier"/>
/// does and keeps why it refused, for the operator's log. One instance serves one handshake, so two
/// handshakes at once never mix their refusals.
/// </summary>
/// <param name="verifier">The verifier that decides.</param>
internal sealed class ClientCertificateCheck(ClientCertificateVerifier verifier)
{
    /// <summary>The refusal of a client that sent no certificate.</summary>
    public const string NoneSent = "The remote certificate was rejected: the client sent none.";

    /// <summary>The refusal of a certificate that does not verify against the trust anchors.</summary>
    public const string NotTrusted = "The remote certificate was rejected: the client's certificate is not trusted.";

    /// <summary>Why the check refused, or <see langword="null"/> when it has refused nothing.</summary>
    public string? Refusal { get; private set; }

    /// <summary>
    /// The <see cref="RemoteCertificateValidationCallback"/> a server handshake uses: it ignores
    /// the platform's own chain and errors and answers <see cref="ClientCertificateVerifier.IsTrusted"/>.
    /// </summary>
    /// <param name="sender">The <see cref="SslStream"/>; unused.</param>
    /// <param name="certificate">The client's certificate, or <see langword="null"/>.</param>
    /// <param name="chain">The platform's chain; unused.</param>
    /// <param name="sslPolicyErrors">The platform's verdict; unused.</param>
    /// <returns>Whether the handshake may go on.</returns>
    public bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors sslPolicyErrors) =>
        Keep(verifier.IsTrusted(certificate), certificate is null ? NoneSent : NotTrusted);

    /// <summary>
    /// The chain check a hand-built TLS 1.3 handshake asks, which answers
    /// <see cref="ClientCertificateVerifier.IsChainTrusted"/>.
    /// </summary>
    /// <param name="certificates">The DER certificates the client sent, its own first; at least one.</param>
    /// <returns>Whether the handshake may go on.</returns>
    public bool IsChainTrusted(IReadOnlyList<ReadOnlyMemory<byte>> certificates) =>
        Keep(verifier.IsChainTrusted(certificates), NotTrusted);

    private bool Keep(bool isTrusted, string refusal)
    {
        if (!isTrusted)
        {
            Refusal = refusal;
        }

        return isTrusted;
    }
}
