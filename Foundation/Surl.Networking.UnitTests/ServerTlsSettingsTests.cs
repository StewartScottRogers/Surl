using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

[TestClass]
public sealed class ServerTlsSettingsTests
{
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    [TestMethod]
    public void CanServeTls13Stream_CertificateNoClientCertificateAndTls13_IsTrue()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        Assert.IsTrue(settings.CanServeTls13Stream);
    }

    [TestMethod]
    public void CanServeTls13Stream_ClientCertificateRequired_IsTrue()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var settings = new ServerTlsSettings(certificate, [], [authority.Certificate], Time);

        Assert.IsTrue(settings.CanServeTls13Stream);
    }

    [TestMethod]
    public void CreateTls13Options_NoTrustAnchors_RequestsNoClientCertificate()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        var options = settings.CreateTls13Options([], out var key);
        using (key)
        {
            Assert.IsNull(options.TrustsClientCertificateChain);
        }
    }

    [TestMethod]
    public void CreateTls13Options_TrustAnchors_TrustsAChainThatEndsAtAnAnchorWithItsIntermediate()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var root = TestCertificates.CreateCertificateAuthority("CN=surl test root");
        using var intermediate = TestCertificates.CreateIntermediateAuthority(root, "CN=surl test intermediate");
        using var client = TestCertificates.CreatePublicClientCertificate(intermediate);
        using var stranger = TestCertificates.CreateCertificateAuthority("CN=stranger CA");
        using var settings = new ServerTlsSettings(certificate, [], [root.Certificate], Time);

        var options = settings.CreateTls13Options([], out var key);
        using (key)
        {
            Assert.IsNotNull(options.TrustsClientCertificateChain);
            Assert.IsTrue(options.TrustsClientCertificateChain([client.RawData, intermediate.Certificate.RawData]));
            Assert.IsFalse(options.TrustsClientCertificateChain([client.RawData]));
            Assert.IsFalse(options.TrustsClientCertificateChain([client.RawData, stranger.Certificate.RawData]));
        }
    }

    [TestMethod]
    public void CanServeTls13Stream_Tls13NotAccepted_IsFalse()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time)
        {
            AcceptedVersions = new TlsVersionRange(SslProtocols.Tls12, SslProtocols.Tls12),
        };

        Assert.IsFalse(settings.CanServeTls13Stream);
    }

    [TestMethod]
    public void CanServeTls13Stream_TlsSrp_IsFalse()
    {
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();
        using var settings = ServerTlsSettings.ForTlsSrp(new Surl.TlsSrp.TlsSrpAccounts([], new byte[32]), random);

        Assert.IsFalse(settings.CanServeTls13Stream);
    }

    [TestMethod]
    public void CreateTls13Options_EcdsaCertificateAndIntermediate_CarriesChainKeyAndProtocols()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var settings = new ServerTlsSettings(certificate, [authority.Certificate], [], Time);

        var options = settings.CreateTls13Options([SslApplicationProtocol.Http2, SslApplicationProtocol.Http11], out var key);
        using (key)
        {
            Assert.IsInstanceOfType<System.Security.Cryptography.ECDsa>(key);
            Assert.HasCount(2, options.CertificateChain);
            CollectionAssert.AreEqual(certificate.RawData, options.CertificateChain[0].ToArray());
            CollectionAssert.AreEqual(authority.Certificate.RawData, options.CertificateChain[1].ToArray());
            CollectionAssert.AreEqual(new[] { "h2", "http/1.1" }, options.ApplicationProtocols.ToArray());
        }
    }

    [TestMethod]
    public void CreateTls13Options_RsaCertificate_UsesAnRsaKey()
    {
        using var certificate = TestCertificates.CreateRsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        _ = settings.CreateTls13Options([], out var key);
        using (key)
        {
            Assert.IsInstanceOfType<System.Security.Cryptography.RSA>(key);
        }
    }

    [TestMethod]
    public void Constructor_NullArgument_Throws()
    {
        var certificate = TestCertificates.SharedServerCertificate;

        Assert.ThrowsExactly<ArgumentNullException>(() => new ServerTlsSettings(null!, [], [], Time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ServerTlsSettings(certificate, null!, [], Time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ServerTlsSettings(certificate, [], null!, Time));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ServerTlsSettings(certificate, [], [], null!));
    }

    [TestMethod]
    public void ForTlsSrp_NullArgument_Throws()
    {
        var accounts = new Surl.TlsSrp.TlsSrpAccounts([], new byte[Surl.TlsSrp.TlsSrpAccounts.SimulationSecretLength]);
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => ServerTlsSettings.ForTlsSrp(null!, random));
        Assert.ThrowsExactly<ArgumentNullException>(() => ServerTlsSettings.ForTlsSrp(accounts, null!));
    }

    [TestMethod]
    public void ForTlsSrp_Accounts_CarriesThemAsksForNoClientCertificateAndDisposesHarmlessly()
    {
        var accounts = new Surl.TlsSrp.TlsSrpAccounts([], new byte[Surl.TlsSrp.TlsSrpAccounts.SimulationSecretLength]);
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();

        using var settings = ServerTlsSettings.ForTlsSrp(accounts, random);
        settings.Dispose();

        Assert.AreSame(accounts, settings.TlsSrpAccounts);
        Assert.AreSame(random, settings.TlsSrpRandom);
        Assert.IsFalse(settings.RequiresClientCertificate);
    }

    [TestMethod]
    public void TlsSrpAccounts_CertificateSettings_IsNull()
    {
        var certificate = TestCertificates.SharedServerCertificate;

        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        Assert.IsNull(settings.TlsSrpAccounts);
        Assert.IsNull(settings.TlsSrpRandom);
    }

    [TestMethod]
    public void Constructor_CertificateWithoutPrivateKey_Throws()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.RawData);

        Assert.ThrowsExactly<ArgumentException>(() => new ServerTlsSettings(publicOnly, [], [], Time));
    }

    [TestMethod]
    public void CreateAuthenticationOptions_NoTrustAnchors_RequestsNoClientCertificate()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        var options = settings.CreateAuthenticationOptions([]);

        Assert.IsFalse(settings.RequiresClientCertificate);
        Assert.IsFalse(options.ClientCertificateRequired);
        Assert.IsNull(options.RemoteCertificateValidationCallback);
        Assert.IsNull(options.ApplicationProtocols);
        Assert.IsNotNull(options.ServerCertificateContext);
        Assert.AreEqual(X509RevocationMode.NoCheck, options.CertificateRevocationCheckMode);
    }

    [TestMethod]
    public void CreateAuthenticationOptions_Defaults_AcceptTls12AndTls13_RefuseRenegotiation_AndKeepTheSystemCipherSuites()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        var options = settings.CreateAuthenticationOptions([]);

        Assert.AreSame(TlsVersionRange.Default, settings.AcceptedVersions);
        Assert.AreEqual(SslProtocols.Tls12 | SslProtocols.Tls13, options.EnabledSslProtocols);
        Assert.IsFalse(options.AllowRenegotiation);
#pragma warning disable CA1416 // Reading the policy is what proves it was never set; setting it is what Windows lacks.
        Assert.IsNull(options.CipherSuitesPolicy);
#pragma warning restore CA1416
    }

    [TestMethod]
    public void CreateAuthenticationOptions_GrpcsListenerWithDefaults_EnablesOnlyTls12AndTls13AndOffersH2ThenHttp11()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time);

        var options = settings.CreateAuthenticationOptions(
            TlsApplicationProtocols.ForListener(new Surl.Protocol.Abstractions.ListenUrl("grpcs", "127.0.0.1", 0)));

        // RFC 9113 section 9.2: HTTP/2 over TLS needs TLS 1.2 or later, so neither TLS 1.0 nor TLS 1.1 is enabled.
        Assert.AreEqual(SslProtocols.Tls12 | SslProtocols.Tls13, options.EnabledSslProtocols);
        CollectionAssert.AreEqual(new[] { SslApplicationProtocol.Http2, SslApplicationProtocol.Http11 }, options.ApplicationProtocols);
    }

    [TestMethod]
    public void CreateAuthenticationOptions_AcceptedVersionsSet_EnablesExactlyThoseVersions()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var settings = new ServerTlsSettings(certificate, [], [], Time)
        {
            AcceptedVersions = new TlsVersionRange(SslProtocols.Tls13, SslProtocols.Tls13),
        };

        var options = settings.CreateAuthenticationOptions([]);

        Assert.AreEqual(SslProtocols.Tls13, options.EnabledSslProtocols);
        Assert.IsFalse(options.AllowRenegotiation);
    }

    [TestMethod]
    public void AcceptedVersions_Null_Throws()
    {
        var certificate = TestCertificates.SharedServerCertificate;

        Assert.ThrowsExactly<ArgumentNullException>(() => new ServerTlsSettings(certificate, [], [], Time) { AcceptedVersions = null! });
    }

    [TestMethod]
    public void CreateAuthenticationOptions_TrustAnchorsAndAlpn_RequiresAClientCertificateAndOffersTheProtocols()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        using var authority = TestCertificates.CreateCertificateAuthority("CN=surl test CA");
        using var settings = new ServerTlsSettings(certificate, [], [authority.Certificate], Time);

        var options = settings.CreateAuthenticationOptions([SslApplicationProtocol.Http11]);

        Assert.IsTrue(settings.RequiresClientCertificate);
        Assert.IsTrue(options.ClientCertificateRequired);
        Assert.IsNotNull(options.RemoteCertificateValidationCallback);
        CollectionAssert.AreEqual(new[] { SslApplicationProtocol.Http11 }, options.ApplicationProtocols);
    }

    [TestMethod]
    public void CreateAuthenticationOptions_Intermediates_AreInTheCertificateContext()
    {
        // A self-signed authority would be trimmed from the context as a root on Linux and macOS.
        // On Windows the context adds intermediates to the user's CA store, where a same-named
        // certificate with another key makes the chain engine fail ("An unknown chain building
        // error occurred", BL-080). So each run's subjects are unique, and the run removes its
        // intermediate from the store again.
        var run = Guid.NewGuid().ToString("N");
        using var root = TestCertificates.CreateCertificateAuthority($"CN=surl test root {run}");
        using var intermediate = TestCertificates.CreateIntermediateAuthority(root, $"CN=surl test intermediate {run}");
        using var certificate = TestCertificates.CreateSignedCertificate(
            intermediate, TestCertificates.ServerAuthenticationUsage, TestCertificates.Now.AddDays(-1), TestCertificates.Now.AddDays(1));

        try
        {
            using var settings = new ServerTlsSettings(certificate, [intermediate.Certificate], [], Time);

            var context = settings.CreateAuthenticationOptions([]).ServerCertificateContext!;

            Assert.AreEqual(certificate.Thumbprint, context.TargetCertificate.Thumbprint);
            Assert.AreEqual(intermediate.Certificate.Thumbprint, context.IntermediateCertificates.Single().Thumbprint);
        }
        finally
        {
            TestCertificates.RemoveFromWindowsIntermediateStores(intermediate.Certificate);
        }
    }

    [TestMethod]
    public void Dispose_IntermediatesTheStoreLackedBefore_AreRemovedAndOnesItHeldStay()
    {
        using var root = TestCertificates.CreateCertificateAuthority("CN=surl store root");
        using var added = TestCertificates.CreateIntermediateAuthority(root, "CN=surl store added");
        using var held = TestCertificates.CreateIntermediateAuthority(root, "CN=surl store held");
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var store = new FakeUserIntermediateStore(held.Certificate);
        var settings = new ServerTlsSettings(certificate, [added.Certificate, held.Certificate], [], Time, null, new IntermediateStoreLeases(store));

        settings.Dispose();

        CollectionAssert.AreEqual(new[] { added.Certificate.Thumbprint }, store.Removed);
    }

    [TestMethod]
    public void Dispose_TwoSettingsOnTheSameChain_RemoveTheIntermediateOnlyWhenTheLastIsDisposed()
    {
        using var root = TestCertificates.CreateCertificateAuthority("CN=surl shared root");
        using var intermediate = TestCertificates.CreateIntermediateAuthority(root, "CN=surl shared intermediate");
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var store = new FakeUserIntermediateStore();
        var leases = new IntermediateStoreLeases(store);
        var first = new ServerTlsSettings(certificate, [intermediate.Certificate, intermediate.Certificate], [], Time, null, leases);
        var second = new ServerTlsSettings(certificate, [intermediate.Certificate], [], Time, null, leases);

        first.Dispose();
        var removedAfterTheFirst = store.Removed.Count;
        second.Dispose();
        second.Dispose();

        Assert.AreEqual(0, removedAfterTheFirst);
        CollectionAssert.AreEqual(new[] { intermediate.Certificate.Thumbprint }, store.Removed);
    }

    [TestMethod]
    public void Dispose_AnIntermediateTheUserHeldAlongsideALeasedOne_IsNeverRemoved()
    {
        using var root = TestCertificates.CreateCertificateAuthority("CN=surl users root");
        using var users = TestCertificates.CreateIntermediateAuthority(root, "CN=surl users intermediate");
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var store = new FakeUserIntermediateStore(users.Certificate);
        var leases = new IntermediateStoreLeases(store);
        var first = new ServerTlsSettings(certificate, [users.Certificate], [], Time, null, leases);
        var second = new ServerTlsSettings(certificate, [users.Certificate], [], Time, null, leases);

        first.Dispose();
        second.Dispose();

        Assert.IsEmpty(store.Removed);
    }

    [TestMethod]
    public void Constructor_TheContextCannotBeBuilt_RemovesWhatWasAddedAndRethrows()
    {
        using var root = TestCertificates.CreateCertificateAuthority("CN=surl failing root");
        using var intermediate = TestCertificates.CreateIntermediateAuthority(root, "CN=surl failing intermediate");
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var store = new FakeUserIntermediateStore();

        Assert.ThrowsExactly<CryptographicException>(() => new ServerTlsSettings(
            certificate, [intermediate.Certificate], [], Time, (_, _) => throw new CryptographicException("chain"), new IntermediateStoreLeases(store)));

        CollectionAssert.AreEqual(new[] { intermediate.Certificate.Thumbprint }, store.Removed);
    }

    [TestMethod]
    public void Constructor_AContextFactory_MakesTheContextTheSettingsServe()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        SslStreamCertificateContext? made = null;

        using var settings = new ServerTlsSettings(
            certificate, [], [], Time, (serving, intermediates) => made = SslStreamCertificateContext.Create(serving, intermediates, offline: true));

        Assert.AreSame(made, settings.CreateAuthenticationOptions([]).ServerCertificateContext);
    }

    [TestMethod]
    public void UserIntermediateStores_ForAnotherPlatform_HoldsEverythingAndRemovesNothing()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        var store = UserIntermediateStores.For(isWindows: false);

        Assert.IsTrue(store.Contains(certificate));
        store.Remove(certificate);
    }

    [TestMethod]
    public void UserIntermediateStores_RemoveEach_PassesEveryHeldCertificateToTheRemovalInOrder()
    {
        var first = TestCertificates.SharedServerCertificate;
        var second = TestCertificates.SharedServableCertificate;
        List<X509Certificate2> removed = [];

        UserIntermediateStores.RemoveEach([first, second], removed.Add);

        Assert.HasCount(2, removed);
        Assert.AreSame(first, removed[0]);
        Assert.AreSame(second, removed[1]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Dispose_AChainWithAFreshIntermediate_HoldsItWhileServingAndNeverThrows()
    {
        // Whether the store lets the removal through depends on the machine (a hosted runner denies it),
        // so this asserts only what holds either way; the removal itself is proved over a fake store.
        var run = Guid.NewGuid().ToString("N");
        using var root = TestCertificates.CreateCertificateAuthority($"CN=surl store root {run}");
        using var intermediate = TestCertificates.CreateIntermediateAuthority(root, $"CN=surl store intermediate {run}");
        using var certificate = TestCertificates.CreateSignedCertificate(
            intermediate, TestCertificates.ServerAuthenticationUsage, TestCertificates.Now.AddDays(-1), TestCertificates.Now.AddDays(1));

        try
        {
            var settings = new ServerTlsSettings(certificate, [intermediate.Certificate], [], Time);
            var heldWhileServing = IsInUserCaStore(intermediate.Certificate);

            settings.Dispose();

            Assert.IsTrue(heldWhileServing, "Schannel needs the intermediate in the store while the settings serve it.");
        }
        finally
        {
            TestCertificates.RemoveFromWindowsIntermediateStores(intermediate.Certificate);
        }
    }

    private static bool IsInUserCaStore(X509Certificate2 certificate)
    {
        using var store = new X509Store(StoreName.CertificateAuthority, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false).Count > 0;
    }

    [TestMethod]
    public void Dispose_TheStoreRefusesTheRemoval_DoesNotThrowAndTheLeaseIsStillReleased()
    {
        using var root = TestCertificates.CreateCertificateAuthority("CN=surl refusing root");
        using var intermediate = TestCertificates.CreateIntermediateAuthority(root, "CN=surl refusing intermediate");
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var store = new FakeUserIntermediateStore { RefuseRemoval = true };
        var leases = new IntermediateStoreLeases(store);
        var first = new ServerTlsSettings(certificate, [intermediate.Certificate], [], Time, null, leases);

        first.Dispose();
        first.Dispose();
        store.RefuseRemoval = false;
        var second = new ServerTlsSettings(certificate, [intermediate.Certificate], [], Time, null, leases);
        second.Dispose();

        Assert.AreEqual(1, store.RemoveCalls.Count - store.Removed.Count);
        CollectionAssert.AreEqual(new[] { intermediate.Certificate.Thumbprint }, store.Removed);
    }

    private sealed class FakeUserIntermediateStore(params X509Certificate2[] held) : IUserIntermediateStore
    {
        private readonly HashSet<string> heldThumbprints = [.. held.Select(certificate => certificate.Thumbprint)];

        public bool RefuseRemoval { get; set; }

        public List<string> RemoveCalls { get; } = [];

        public List<string> Removed { get; } = [];

        public bool Contains(X509Certificate2 certificate) => heldThumbprints.Contains(certificate.Thumbprint);

        public void Remove(X509Certificate2 certificate)
        {
            RemoveCalls.Add(certificate.Thumbprint);
            if (RefuseRemoval)
            {
                throw new CryptographicException("Access is denied.");
            }

            Removed.Add(certificate.Thumbprint);
        }
    }

    [TestMethod]
    public void Dispose_Twice_IsHarmless()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var settings = new ServerTlsSettings(certificate, [], [], Time);

        settings.Dispose();
        settings.Dispose();

        Assert.IsTrue(certificate.HasPrivateKey);
    }
}
