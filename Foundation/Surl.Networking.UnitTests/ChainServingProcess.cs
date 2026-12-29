using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// The second process <see cref="ForceEndedServerTests"/> ends by force (see <c>StartupHook</c>): it serves
/// the chain in a directory through <see cref="ServerTlsSettings"/> on a loopback port it writes to standard
/// output, and never disposes the settings.
/// </summary>
internal static class ChainServingProcess
{
    public const string ChainDirectoryVariable = "SURL_TEST_SERVE_CHAIN";

    public const string LeafFileName = "leaf.pfx";

    public const string IntermediateFileName = "intermediate.cer";

    /// <summary>Serves until standard input closes, as it does when the test process dies, then exits.</summary>
    public static void ServeUntilInputCloses(string chainDirectory)
    {
        var leaf = X509CertificateLoader.LoadPkcs12FromFile(
            Path.Combine(chainDirectory, LeafFileName), password: null, X509KeyStorageFlags.DefaultKeySet | X509KeyStorageFlags.Exportable);
        var intermediate = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(chainDirectory, IntermediateFileName));
        var settings = new ServerTlsSettings(leaf, [intermediate], [], TimeProvider.System);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Console.WriteLine(((IPEndPoint)listener.LocalEndpoint).Port);
        _ = ServeAsync(listener, settings);
        _ = Console.In.ReadToEnd();
        Environment.Exit(0);
    }

    private static async Task ServeAsync(TcpListener listener, ServerTlsSettings settings)
    {
        while (true)
        {
            using var accepted = await listener.AcceptTcpClientAsync();
            await using var tls = new SslStream(accepted.GetStream());
            await tls.AuthenticateAsServerAsync(settings.CreateAuthenticationOptions([]));
            await tls.WriteAsync(new byte[] { 1 });
            _ = await tls.ReadAsync(new byte[1]);
        }
    }
}
