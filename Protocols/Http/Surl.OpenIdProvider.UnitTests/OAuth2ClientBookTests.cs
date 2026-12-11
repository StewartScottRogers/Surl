namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2ClientBookTests
{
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