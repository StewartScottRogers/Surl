using System.Security.Cryptography;

namespace Surl.Extended.Protocol.SocketIo.UnitTests;

[TestClass]
public sealed class SocketIoRandomIdTests
{
    [TestMethod]
    public void Create_IsTwentyBase64UrlCharactersAndFreshEachTime()
    {
        using var random = RandomNumberGenerator.Create();

        var first = SocketIoRandomId.Create(random);
        var second = SocketIoRandomId.Create(random);

        Assert.AreEqual(20, first.Length);
        Assert.IsTrue(first.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
        Assert.AreNotEqual(first, second);
        Assert.ThrowsExactly<ArgumentNullException>(() => SocketIoRandomId.Create((RandomNumberGenerator)null!));
    }

    [TestMethod]
    public void Create_FromAnIdentifierSource_IsTwentyCharactersOfItsBytes()
    {
        var id = SocketIoRandomId.Create(new FilledIdentifierRandom());

        Assert.AreEqual("AgICAgICAgICAgICAgIC", id);
        Assert.ThrowsExactly<ArgumentNullException>(() => SocketIoRandomId.Create((Surl.Protocol.Abstractions.IIdentifierRandom)null!));
    }

    private sealed class FilledIdentifierRandom : Surl.Protocol.Abstractions.IIdentifierRandom
    {
        public void NextBytes(Span<byte> destination) => destination.Fill(2);
    }
}
