using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// What <see cref="TlsHandshakeException.OperatorReason"/> says after a real handshake with a
/// real <see cref="SslStream"/> client over an in-memory pipe, on the <see cref="SslStream"/> path
/// and the hand-built TLS 1.3 one, and that none of it is sent to the client. Only surl's own words
/// are asserted: the platform's differ between operating systems.
/// </summary>
[TestClass]
public sealed class ServerTlsHandshakeFailureReasonTests
{
    private const string NoneSent = "The remote certificate was rejected: the client sent none.";
    private const string NotTrusted = "The remote certificate was rejected: the client's certificate is not trusted.";

    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AuthenticateAsync_TlsSrpClientThatOffersNoSrpSuite_SaysSo()
    {
        using var settings = StreamConnectionTlsSrpTests.RecordedSettings();

        var failure = await FailHandshakeAsync(settings, lacksTls13: false, ClientOptions(SslProtocols.None, null));

        Assert.AreEqual("The TLS handshake failed.", failure.Exception.Message);
        Assert.AreEqual("The ClientHello offers no SRP suite the server can serve.", failure.Exception.OperatorReason);
        AssertNotSent("SRP suite", failure.Sent);
    }

    [TestMethod]
    [DataRow(false, NoneSent, DisplayName = "No certificate")]
    [DataRow(true, NotTrusted, DisplayName = "A stranger's certificate")]
    public async Task AuthenticateAsync_SslStreamRefusesTheClientCertificate_SaysWhetherItWasMissingOrNotTrusted(
        bool sendsACertificate, string expected)
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var stranger = TestCertificates.CreateCertificateAuthority("CN=stranger CA");
        using var clientCertificate = TestCertificates.CreateClientCertificate(stranger);
        using var settings = new ServerTlsSettings(certificate, [], [authority], Time);

        var failure = await FailHandshakeAsync(
            settings, lacksTls13: false, ClientOptions(SslProtocols.None, sendsACertificate ? clientCertificate : null));

        Assert.AreEqual(expected, failure.Exception.OperatorReason);
        AssertNotSent("rejected", failure.Sent);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.OSX)]
    [DataRow(false, NoneSent, DisplayName = "No certificate")]
    [DataRow(true, NotTrusted, DisplayName = "A stranger's certificate")]
    public async Task AuthenticateAsync_HandBuiltTls13RefusesTheClientCertificate_SaysWhetherItWasMissingOrNotTrusted(
        bool sendsACertificate, string expected)
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var stranger = TestCertificates.CreateCertificateAuthority("CN=stranger CA");
        using var clientCertificate = TestCertificates.CreateClientCertificate(stranger);
        using var settings = new ServerTlsSettings(certificate, [], [authority], Time);

        var failure = await FailHandshakeAsync(
            settings, lacksTls13: true, ClientOptions(SslProtocols.Tls13, sendsACertificate ? clientCertificate : null));

        Assert.AreEqual("The TLS 1.3 handshake failed.", failure.Exception.Message);
        Assert.AreEqual(expected, failure.Exception.OperatorReason);
        AssertNotSent("rejected", failure.Sent);
    }

    [TestMethod]
    public async Task AuthenticateAsync_TwoHandshakesAtOnceUnderTheSameSettings_KeepTheirOwnReasons()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var stranger = TestCertificates.CreateCertificateAuthority("CN=stranger CA");
        using var clientCertificate = TestCertificates.CreateClientCertificate(stranger);
        using var settings = new ServerTlsSettings(certificate, [], [authority], Time);

        var failures = await Task.WhenAll(
            FailHandshakeAsync(settings, lacksTls13: false, ClientOptions(SslProtocols.None, null)),
            FailHandshakeAsync(settings, lacksTls13: false, ClientOptions(SslProtocols.None, clientCertificate)));

        Assert.AreEqual(NoneSent, failures[0].Exception.OperatorReason);
        Assert.AreEqual(NotTrusted, failures[1].Exception.OperatorReason);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "SslStream")]
    [DataRow(true, DisplayName = "The hand-built path's first record")]
    public async Task AuthenticateAsync_ClientSendsNoTls_SaysMoreThanThatTheHandshakeFailed(bool lacksTls13)
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        var handshake = new ServerTlsHandshake(settings, [], new FakeTls13Support(lacksTls13));
        var (serverStream, clientStream) = InMemoryDuplexStream.CreatePair();
        await clientStream.WriteAsync(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\n\r\n"), TestContext.CancellationToken);
        clientStream.CompleteWrites();

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(
            () => handshake.AuthenticateAsync(serverStream, TestContext.CancellationToken));

        Assert.AreNotEqual(failure.Message, failure.OperatorReason);
        Assert.AreEqual(failure.InnerException!.GetBaseException().Message, failure.OperatorReason);
    }

    private static void AssertNotSent(string words, byte[] sent)
    {
        Assert.IsFalse(Encoding.Latin1.GetString(sent).Contains(words, StringComparison.Ordinal));
        Assert.IsFalse(Encoding.Unicode.GetString(sent).Contains(words, StringComparison.Ordinal));
    }

    private static SslClientAuthenticationOptions ClientOptions(SslProtocols protocols, X509Certificate2? clientCertificate) =>
        new()
        {
            TargetHost = "localhost",
            EnabledSslProtocols = protocols,
            RemoteCertificateValidationCallback = (_, _, _, _) => true,
            ClientCertificates = clientCertificate is null ? null : [clientCertificate],
            LocalCertificateSelectionCallback = clientCertificate is null ? null : (_, _, _, _, _) => clientCertificate,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        };

    private async Task<(TlsHandshakeException Exception, byte[] Sent)> FailHandshakeAsync(
        ServerTlsSettings settings, bool lacksTls13, SslClientAuthenticationOptions clientOptions)
    {
        var handshake = new ServerTlsHandshake(settings, [], new FakeTls13Support(lacksTls13));
        var (serverStream, clientStream) = InMemoryDuplexStream.CreatePair();
        var recorded = new SentBytesRecordingStream(serverStream);
        var client = new SslStream(clientStream, leaveInnerStreamOpen: true);
        var clientHandshake = client.AuthenticateAsClientAsync(clientOptions, TestContext.CancellationToken);

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(
            () => handshake.AuthenticateAsync(recorded, TestContext.CancellationToken));

        serverStream.CompleteWrites();
        try
        {
            await clientHandshake;
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException)
        {
            // A TLS 1.3 client may or may not see the refusal before its own handshake ends.
        }

        await client.DisposeAsync();

        return (failure, recorded.Sent);
    }

    private sealed record FakeTls13Support(bool SslStreamLacksTls13Server) : ITls13Support;

    /// <summary>Keeps every byte the server writes to the client.</summary>
    private sealed class SentBytesRecordingStream(Stream inner) : Stream
    {
        private readonly MemoryStream sent = new();

        public byte[] Sent => sent.ToArray();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            sent.Write(buffer.Span);

            return inner.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        // SslStream writes the alert of a handshake it refused synchronously.
        public override void Write(byte[] buffer, int offset, int count)
        {
            sent.Write(buffer, offset, count);
            inner.Write(buffer, offset, count);
        }
    }
}
