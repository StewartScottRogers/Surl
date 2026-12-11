namespace Surl.Conformance;

/// <summary>
/// <c>--version</c> output of pinned clients, shared by the Conformance tests and the upstream test-case
/// tests (compiled into both assemblies; BL-2562).
/// </summary>
internal static class CurlVersionSamples
{
    /// <summary>
    /// The pinned Curl port client's <c>--version</c> (commit b42c319b, measured 2026-11-06), CRLF as
    /// Windows writes it.
    /// </summary>
    internal const string PortVersionOutput =
        "curl 8.22.0 (x86_64-w64-mingw32) libcurl/8.22.0 Schannel\r\n" +
        "Release-Date: 2026-09-02\r\n" +
        "Protocols: dict file ftp ftps gopher gophers http https imap imaps ipfs ipns ldap ldaps mqtt mqtts pop3 pop3s rtsp scp sftp smtp smtps telnet tftp ws wss\r\n" +
        "Features: alt-svc AsynchDNS brotli HSTS HTTPS-proxy IDN IPv6 Kerberos Largefile libz NTLM PSL SPNEGO SSL SSPI threadsafe UnixSockets zstd\r\n";
}
