using System.Text;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class IssuerDirectoryTests
{
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [TestMethod]
    public void Write_ADirectory_IsTheRfc9578Json()
    {
        var key = TestKeys.RfcTokenKey;

        var json = Encoding.UTF8.GetString(IssuerDirectory.Write("/privacy-pass/token-request", [key]));

        Assert.AreEqual($"{{\"issuer-request-uri\":\"/privacy-pass/token-request\",\"token-keys\":[{{\"token-type\":2,\"token-key\":\"{key.EncodeBase64Url()}\"}}]}}", json);
        Assert.AreEqual("/.well-known/private-token-issuer-directory", IssuerDirectory.WellKnownPath);
        Assert.AreEqual("application/private-token-issuer-directory", IssuerDirectory.MediaType);
    }

    [TestMethod]
    public void TryRead_WhatWriteWrote_RoundTrips()
    {
        var key = TestKeys.RfcTokenKey;

        Assert.IsTrue(IssuerDirectory.TryRead(IssuerDirectory.Write("https://issuer.example/request", [key, key]), out var directory));

        Assert.AreEqual("https://issuer.example/request", directory!.IssuerRequestUri);
        Assert.HasCount(2, directory.TokenKeys);
        Assert.AreEqual(2, directory.TokenKeys[0].TokenType);
        CollectionAssert.AreEqual(key.Encode(), directory.TokenKeys[0].TokenKey);
        Assert.IsNull(directory.TokenKeys[0].NotBefore);
    }

    [TestMethod]
    public void TryRead_NotBeforeAndUnknownMembers_AreReadAndIgnored()
    {
        var json = "{\"x\":1,\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":2,\"token-key\":\"AAAA\",\"not-before\":1686913811},{\"token-type\":2,\"token-key\":\"AAAA\",\"not-before\":\"soon\"}]}";

        Assert.IsTrue(IssuerDirectory.TryRead(Utf8(json), out var directory));

        Assert.AreEqual(1686913811L, directory!.TokenKeys[0].NotBefore);
        Assert.IsNull(directory.TokenKeys[1].NotBefore);
    }

    [TestMethod]
    public void TryRead_Anything_Else_IsRefused()
    {
        var tooManyKeys = "{\"issuer-request-uri\":\"/r\",\"token-keys\":[" + string.Join(",", Enumerable.Repeat("{\"token-type\":2,\"token-key\":\"AAAA\"}", 17)) + "]}";
        var cases = new[]
        {
            "not json", "[]", "{\"token-keys\":[]}", "{\"issuer-request-uri\":1,\"token-keys\":[]}",
            "{\"issuer-request-uri\":\"/r\"}", "{\"issuer-request-uri\":\"/r\",\"token-keys\":{}}", tooManyKeys,
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[1]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-key\":\"AAAA\"}]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":\"2\",\"token-key\":\"AAAA\"}]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":-1,\"token-key\":\"AAAA\"}]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":5000000000,\"token-key\":\"AAAA\"}]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":2}]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":2,\"token-key\":5}]}",
            "{\"issuer-request-uri\":\"/r\",\"token-keys\":[{\"token-type\":2,\"token-key\":\"!!!!\"}]}",
        };

        foreach (var json in cases)
        {
            Assert.IsFalse(IssuerDirectory.TryRead(Utf8(json), out var directory), json);
            Assert.IsNull(directory);
        }

        Assert.IsFalse(IssuerDirectory.TryRead(new byte[65537], out _));
    }

    [TestMethod]
    public void Write_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => IssuerDirectory.Write(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => IssuerDirectory.Write("/r", null!));
    }
}
