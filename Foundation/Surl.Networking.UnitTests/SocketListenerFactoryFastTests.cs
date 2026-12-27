using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The parts of <see cref="SocketListenerFactory"/> that open no socket; the rest is in
/// <see cref="SocketListenerFactoryTests"/> (Integration).
/// </summary>
[TestClass]
public sealed class SocketListenerFactoryFastTests
{
    [TestMethod]
    public void Constructors_WithAndWithoutTlsSettings_MakeAListenerFactory()
    {
        var settings = TestCertificates.SharedServerSettings;

        Assert.IsInstanceOfType<IListenerFactory>(new SocketListenerFactory());
        Assert.IsInstanceOfType<IListenerFactory>(new SocketListenerFactory(settings));
    }
}
