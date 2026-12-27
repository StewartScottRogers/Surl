using System.Net.Security;

namespace Surl.Networking;

[TestClass]
public sealed class ClientCertificateCheckTests
{
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    [TestMethod]
    public void Validate_TrustedCertificate_IsAcceptedWhateverThePlatformSaysAndRefusesNothing()
    {
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var client = TestCertificates.CreatePublicClientCertificate(authority);
        var check = new ClientCertificateCheck(new ClientCertificateVerifier([authority.Certificate], Time));

        Assert.IsTrue(check.Validate(new object(), client, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.IsTrue(check.IsChainTrusted([client.RawData]));
        Assert.IsNull(check.Refusal);
    }

    [TestMethod]
    public void Validate_NoCertificate_IsRefusedAsNoneSent()
    {
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        var check = new ClientCertificateCheck(new ClientCertificateVerifier([authority.Certificate], Time));

        Assert.IsFalse(check.Validate(new object(), null, null, SslPolicyErrors.None));
        Assert.AreEqual("The remote certificate was rejected: the client sent none.", check.Refusal);
    }

    [TestMethod]
    public void Validate_AStrangersCertificate_IsRefusedAsNotTrusted()
    {
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var stranger = TestCertificates.CreateCertificateAuthority("CN=stranger CA");
        using var client = TestCertificates.CreatePublicClientCertificate(stranger);
        var check = new ClientCertificateCheck(new ClientCertificateVerifier([authority.Certificate], Time));

        Assert.IsFalse(check.Validate(new object(), client, null, SslPolicyErrors.None));
        Assert.AreEqual("The remote certificate was rejected: the client's certificate is not trusted.", check.Refusal);
    }

    [TestMethod]
    public void IsChainTrusted_AStrangersChain_IsRefusedAsNotTrusted()
    {
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var stranger = TestCertificates.CreateCertificateAuthority("CN=stranger CA");
        using var client = TestCertificates.CreatePublicClientCertificate(stranger);
        var check = new ClientCertificateCheck(new ClientCertificateVerifier([authority.Certificate], Time));

        Assert.IsFalse(check.IsChainTrusted([client.RawData]));
        Assert.AreEqual(ClientCertificateCheck.NotTrusted, check.Refusal);
    }
}
