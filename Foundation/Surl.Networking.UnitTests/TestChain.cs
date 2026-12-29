using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// A root, an intermediate and a leaf of this run's own, so no other test or earlier run shares a thumbprint or
/// a subject. Disposing takes the intermediate out of the user's intermediate store, if a test left it there.
/// </summary>
internal sealed class TestChain : IDisposable
{
    private readonly TestCertificateAuthority root;
    private readonly TestCertificateAuthority intermediate;

    public TestChain()
    {
        var run = Guid.NewGuid().ToString("N");
        root = TestCertificates.CreateCertificateAuthority($"CN=surl test root {run}");
        intermediate = TestCertificates.CreateIntermediateAuthority(root, $"CN=surl test intermediate {run}");
        Leaf = TestCertificates.CreateSignedCertificate(
            intermediate, TestCertificates.ServerAuthenticationUsage, TestCertificates.Now.AddDays(-1), TestCertificates.Now.AddDays(1));
    }

    public X509Certificate2 Intermediate => intermediate.Certificate;

    public X509Certificate2 Leaf { get; }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            using var store = new X509Store(StoreName.CertificateAuthority, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            foreach (var held in store.Certificates.Find(X509FindType.FindByThumbprint, Intermediate.Thumbprint, validOnly: false))
            {
                store.Remove(held);
            }
        }

        Leaf.Dispose();
        intermediate.Dispose();
        root.Dispose();
    }
}
