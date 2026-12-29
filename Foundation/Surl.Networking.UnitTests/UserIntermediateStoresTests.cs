using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

[TestClass]
public sealed class UserIntermediateStoresTests
{
    [TestMethod]
    public void For_AnotherPlatform_IsAStoreThatIsNeverLockedSoNeverTouched()
    {
        var certificate = TestCertificates.SharedServerCertificate;
        var store = UserIntermediateStores.For(isWindows: false);

        store.Add(certificate, "name");
        store.Rename(certificate.Thumbprint, "other");
        store.Remove(certificate.Thumbprint);

        Assert.IsNull(store.TryLock());
        Assert.IsEmpty(store.ReadEntries());
    }

    [TestMethod]
    public void ChangeEach_PassesEveryHeldCertificateToTheChangeInOrder()
    {
        var first = TestCertificates.SharedServerCertificate;
        var second = TestCertificates.SharedServableCertificate;
        List<X509Certificate2> changed = [];

        UserIntermediateStores.ChangeEach([first, second], changed.Add);

        Assert.HasCount(2, changed);
        Assert.AreSame(first, changed[0]);
        Assert.AreSame(second, changed[1]);
    }
}
