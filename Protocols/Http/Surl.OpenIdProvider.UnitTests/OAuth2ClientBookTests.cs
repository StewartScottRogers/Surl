namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2ClientBookTests
{
    [TestMethod]
    public void AddPublic_NewId_IsKnownAndPublicButNeverAuthenticatesWithASecret()
    {
        var book = new OAuth2ClientBook();

        var added = book.AddPublic("pub");

        Assert.IsTrue(added);
        Assert.IsTrue(book.IsPublic("pub"));
        Assert.IsTrue(book.IsKnown("pub"));
        Assert.IsFalse(book.Authenticate("pub", string.Empty));
        Assert.IsFalse(book.AddPublic("pub"));
    }

    [TestMethod]
    public void AddPublic_And_Add_RefuseAnIdTheOtherKindHolds()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");
        book.AddPublic("pub");

        Assert.IsFalse(book.AddPublic("app"));
        Assert.IsFalse(book.Add("pub", "s3cret"));
        Assert.IsFalse(book.IsPublic("app"));
        Assert.IsTrue(book.IsKnown("app"));
        Assert.IsFalse(book.IsKnown("ghost"));
    }

    [TestMethod]
    public void AddPublic_RemoveAndIds_ListTheClientTellWhoWatchesAndDropItsRedirectUris()
    {
        var book = new OAuth2ClientBook();
        var changes = new List<OAuth2BookChange>();
        book.Changed += changes.Add;
        book.Add("app", "s3cret");
        book.AddPublic("pub");
        book.AddRedirectUri("pub", "https://a.example/cb");
        book.AddPublic("pub");

        var ids = book.Ids();
        var removed = book.Remove("pub");

        CollectionAssert.AreEqual(new[] { "app", "pub" }, ids.ToArray());
        Assert.IsTrue(removed);
        Assert.IsFalse(book.IsKnown("pub"));
        Assert.IsFalse(book.IsRegisteredRedirectUri("pub", "https://a.example/cb"));
        Assert.AreEqual(new OAuth2BookChange(OAuth2BookChangeKind.Written, "client/pub"), changes[1]);
        Assert.HasCount(3, changes);
        Assert.AreEqual(new OAuth2BookChange(OAuth2BookChangeKind.Deleted, "client/pub"), changes[2]);
    }

    [TestMethod]
    public void AddRedirectUri_RegisteredForAClient_MatchesOnlyExactly()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");
        book.AddPublic("pub");

        Assert.IsTrue(book.AddRedirectUri("app", "https://a.example/cb"));
        Assert.IsTrue(book.AddRedirectUri("pub", "https://a.example/cb"));
        Assert.IsFalse(book.AddRedirectUri("app", "https://a.example/cb"));
        Assert.IsFalse(book.AddRedirectUri("ghost", "https://a.example/cb"));
        Assert.IsTrue(book.IsRegisteredRedirectUri("app", "https://a.example/cb"));
        Assert.IsFalse(book.IsRegisteredRedirectUri("app", "https://a.example/cb/"));
        Assert.IsFalse(book.IsRegisteredRedirectUri("app", "https://A.example/cb"));
        Assert.IsFalse(book.IsRegisteredRedirectUri("ghost", "https://a.example/cb"));
    }

    [TestMethod]
    public void Authenticate_RightSecret_IsTrue()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");

        Assert.IsTrue(book.Authenticate("app", "s3cret"));
    }

    [TestMethod]
    public void Authenticate_WrongSecret_IsFalse()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");

        Assert.IsFalse(book.Authenticate("app", "S3cret"));
    }

    [TestMethod]
    public void Authenticate_UnknownClient_IsFalse()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");

        Assert.IsFalse(book.Authenticate("other", "s3cret"));
    }

    [TestMethod]
    public void Add_ClientIdAlreadyInTheBook_IsFalseAndKeepsTheFirstSecret()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "first");

        var added = book.Add("app", "second");

        Assert.IsFalse(added);
        Assert.IsTrue(book.Authenticate("app", "first"));
        Assert.IsFalse(book.Authenticate("app", "second"));
    }
}
