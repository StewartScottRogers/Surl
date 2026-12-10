using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2540: a test's own protocol server declares IsImplicitTls and is then served over TLS from the first byte.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task StartAsync_ACustomServerDeclaringImplicitTlsWithSelfSigned_AnswersATlsClientFromTheFirstByte()
    {
        var options = ApiTestSeams.Options("echos://127.0.0.1:0");
        options.SelfSigned = true;
        options.ProtocolServers.Add(new SurlProtocolServer("echos", _ => new EchoServer("echos")) { IsImplicitTls = true });
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        using var pinned = X509Certificate2.CreateFromPem(server.SelfSignedCertificatePem!);

        using var client = new TcpClient();
        await client.ConnectAsync(server.BoundUrl.Host, server.BoundUrl.Port, TestContext.CancellationToken);
        await using var tls = new SslStream(client.GetStream(), false, (_, certificate, _, _) => TrustsOnly(pinned, certificate as X509Certificate2));
        await tls.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions { TargetHost = "127.0.0.1" },
            TestContext.CancellationToken);
        await tls.WriteAsync("ping"u8.ToArray(), TestContext.CancellationToken);
        await tls.FlushAsync(TestContext.CancellationToken);
        var answer = new byte[4];
        await tls.ReadExactlyAsync(answer, TestContext.CancellationToken);

        Assert.AreEqual("ping", Encoding.ASCII.GetString(answer));
    }

    [TestMethod]
    public async Task StartAsync_ACustomServerDeclaringImplicitTlsWithoutACertificate_IsRefusedLikeABuiltInOne()
    {
        var options = ApiTestSeams.Options("echos://127.0.0.1:0");
        options.ProtocolServers.Add(new SurlProtocolServer("echos", _ => new EchoServer("echos")) { IsImplicitTls = true });

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            async () => await SurlServer.StartAsync(options, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.CertificateProblem, refusal.ExitCode);
    }

    [TestMethod]
    public async Task StartAsync_ACustomServerNotDeclaringImplicitTls_NeedsNoCertificate()
    {
        var options = ApiTestSeams.Options("echo://127.0.0.1:0");
        options.ProtocolServers.Add(new SurlProtocolServer("echo", _ => new EchoServer()));

        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);

        Assert.IsNull(server.SelfSignedCertificatePem);
    }
}
