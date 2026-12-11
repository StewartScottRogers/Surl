using System.Text;
using Surl.PeerDisclosure;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class PlantedPeerSecretsTests
{
    [TestMethod]
    public void All_HoldsEachPlantedValueOnce()
    {
        CollectionAssert.AreEquivalent(
            new[] { PlantedPeerSecrets.WindowsPath, PlantedPeerSecrets.PosixPath, PlantedPeerSecrets.UserName, PlantedPeerSecrets.ExceptionMessage, PlantedPeerSecrets.VersionString },
            PlantedPeerSecrets.All.ToArray());
    }

    [TestMethod]
    public void Values_HaveTheirShape()
    {
        Assert.IsTrue(PlantedPeerSecrets.WindowsPath.Contains('\\', StringComparison.Ordinal));
        Assert.IsTrue(PlantedPeerSecrets.PosixPath.StartsWith('/'));
        Assert.IsTrue(PlantedPeerSecrets.WindowsPath.Contains(PlantedPeerSecrets.UserName, StringComparison.Ordinal));
        Assert.IsTrue(PlantedPeerSecrets.PosixPath.Contains(PlantedPeerSecrets.UserName, StringComparison.Ordinal));
    }

    [TestMethod]
    public void ContainsAny_FindsEachValueInRawUtf8AndBothUtf16Forms()
    {
        foreach (var value in PlantedPeerSecrets.All)
        {
            foreach (var encoding in new Encoding[] { Encoding.Latin1, Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode })
            {
                var sent = Surround(encoding.GetBytes(value));

                Assert.IsTrue(PlantedPeerSecrets.ContainsAny(sent), $"{value} as {encoding.EncodingName}");
            }
        }
    }

    [TestMethod]
    public void ContainsAny_FindsAValueThatIsAllThatWasSent()
    {
        Assert.IsTrue(PlantedPeerSecrets.ContainsAny(Encoding.ASCII.GetBytes(PlantedPeerSecrets.VersionString)));
    }

    [TestMethod]
    public void ContainsAny_IsFalseForOrdinaryAnswersAndForNothing()
    {
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny("550 No such file\r\n"u8));
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny([]));
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.ASCII.GetBytes(PlantedPeerSecrets.UserName[..^1])));
    }

    private static byte[] Surround(byte[] inner) => [.. "HEAD "u8, .. inner, .. " TAIL"u8];
}
