namespace Surl.Networking;

[TestClass]
public sealed class ServedIntermediateMarkTests
{
    [TestMethod]
    public void ReadOwners_WhatWriteMade_IsTheOwnersInOrder()
    {
        var first = new ServedIntermediateOwner(1234, 638_700_000_000_000_000, "a1");
        var second = new ServedIntermediateOwner(5678, 638_700_000_000_000_001, "b2");

        var name = ServedIntermediateMark.Write([first, second]);

        Assert.AreEqual("Surl served intermediate, in use by 1234/638700000000000000/a1 5678/638700000000000001/b2", name);
        CollectionAssert.AreEqual(new[] { first, second }, ServedIntermediateMark.ReadOwners(name)!.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Contoso intermediate")]
    [DataRow("Surl served intermediate, in use by ")]
    [DataRow("Surl served intermediate, in use by 12/34")]
    [DataRow("Surl served intermediate, in use by x/34/a")]
    [DataRow("Surl served intermediate, in use by 12/x/a")]
    [DataRow("Surl served intermediate, in use by 12/34/a junk")]
    public void ReadOwners_AnyOtherName_IsNull(string friendlyName) =>
        Assert.IsNull(ServedIntermediateMark.ReadOwners(friendlyName));
}
