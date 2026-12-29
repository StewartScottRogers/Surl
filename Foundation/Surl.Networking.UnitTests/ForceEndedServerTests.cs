using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// A server ended by force disposes nothing, so what it put into the user's intermediate store stays until the
/// next start of a server with a chain takes it out (ADR-0238). Real processes and the real store: the
/// certificates are this run's own, and are removed by thumbprint whatever happens.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class ForceEndedServerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AServerWithAChain_EndedByForce_TheNextStartWithAChainTakesItsIntermediateOut()
    {
        using var served = new TestChain();
        using var next = new TestChain();
        var directory = Directory.CreateTempSubdirectory("surl-chain-");
        try
        {
            await File.WriteAllBytesAsync(
                Path.Combine(directory.FullName, ChainServingProcess.LeafFileName), served.Leaf.Export(X509ContentType.Pkcs12), TestContext.CancellationToken);
            await File.WriteAllBytesAsync(
                Path.Combine(directory.FullName, ChainServingProcess.IntermediateFileName), served.Intermediate.RawData, TestContext.CancellationToken);
            using var server = StartServingProcess(directory.FullName);
            try
            {
                var port = int.Parse((await server.StandardOutput.ReadLineAsync(TestContext.CancellationToken))!, CultureInfo.InvariantCulture);
                Assert.IsTrue(await IsSentTheIntermediateAsync(port, SslProtocols.Tls12, served.Intermediate));
                Assert.IsTrue(await IsSentTheIntermediateAsync(port, SslProtocols.Tls13, served.Intermediate));
            }
            finally
            {
                server.Kill();
                await server.WaitForExitAsync(TestContext.CancellationToken);
            }

            Assert.IsTrue(IsInUserStore(served.Intermediate), "A process ended by force removes nothing.");

            new ServerTlsSettings(next.Leaf, [next.Intermediate], [], TimeProvider.System).Dispose();

            Assert.IsFalse(IsInUserStore(served.Intermediate), "The next start with a chain takes it out.");
            Assert.IsFalse(IsInUserStore(next.Intermediate));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Process StartServingProcess(string chainDirectory)
    {
        var assembly = typeof(ForceEndedServerTests).Assembly.Location;
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(assembly);
        start.Environment["DOTNET_STARTUP_HOOKS"] = assembly;
        start.Environment[ChainServingProcess.ChainDirectoryVariable] = chainDirectory;

        return Process.Start(start)!;
    }

    private async Task<bool> IsSentTheIntermediateAsync(int port, SslProtocols protocol, X509Certificate2 intermediate)
    {
        var sent = false;
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port, TestContext.CancellationToken);
        await using var tls = new SslStream(client.GetStream());
        await tls.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = "localhost",
                EnabledSslProtocols = protocol,
                AllowTlsResume = false,
                RemoteCertificateValidationCallback = (_, _, chain, _) =>
                {
                    // The extra store holds what the server sent.
                    sent = chain!.ChainPolicy.ExtraStore.Any(certificate => certificate.Thumbprint == intermediate.Thumbprint);
                    return true;
                },
            },
            TestContext.CancellationToken);
        _ = await tls.ReadAsync(new byte[1], TestContext.CancellationToken);
        await tls.WriteAsync(new byte[] { 1 }, TestContext.CancellationToken);

        return sent;
    }

    private static bool IsInUserStore(X509Certificate2 certificate)
    {
        using var store = new X509Store(StoreName.CertificateAuthority, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);

        return store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false).Count > 0;
    }
}
