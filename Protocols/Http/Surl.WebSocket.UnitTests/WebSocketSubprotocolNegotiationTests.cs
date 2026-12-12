namespace Surl.WebSocket;

/// <summary>
/// The offer a client makes in <c>Sec-WebSocket-Protocol</c> (RFC 6455 section 4.1) and the choice
/// of the first name in the client's order that a server serves (ADR-0225 decision 2).
/// </summary>
[TestClass]
public sealed class WebSocketSubprotocolNegotiationTests
{
    [TestMethod]
    public void Read_SectionOneNineExample_ListsBothNamesInOrder()
    {
        var head = UpgradeRequests.Head(replacements: ("Sec-WebSocket-Protocol", "chat, superchat"));

        var offer = WebSocketSubprotocolOffer.Read(head);

        CollectionAssert.AreEqual(new[] { "chat", "superchat" }, offer.Names.ToArray());
        Assert.IsTrue(offer.IsWellFormed);
    }

    [TestMethod]
    public void Read_NoField_OffersNothingAndIsWellFormed()
    {
        var offer = WebSocketSubprotocolOffer.Read(UpgradeRequests.Head());

        Assert.IsEmpty(offer.Names.ToList());
        Assert.IsTrue(offer.IsWellFormed);
    }

    [TestMethod]
    public void Read_SeveralFields_JoinsThemAsOneList()
    {
        var head = new Surl.HttpMessage.HttpRequestHead(
            "GET",
            "/chat",
            new Version(1, 1),
            [new("Sec-WebSocket-Protocol", "a"), new("Sec-WebSocket-Protocol", "\tb ,c")]);

        var offer = WebSocketSubprotocolOffer.Read(head);

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, offer.Names.ToArray());
        Assert.IsTrue(offer.IsWellFormed);
    }

    [TestMethod]
    public void Read_EmptyElement_IsMalformedAndKeepsTheRest()
    {
        var offer = WebSocketSubprotocolOffer.Read(UpgradeRequests.Head(replacements: ("Sec-WebSocket-Protocol", "a,,b")));

        CollectionAssert.AreEqual(new[] { "a", "b" }, offer.Names.ToArray());
        Assert.IsFalse(offer.IsWellFormed);
    }

    [TestMethod]
    public void Read_EmptyValue_IsMalformedAndOffersNothing()
    {
        var offer = WebSocketSubprotocolOffer.Read(UpgradeRequests.Head(replacements: ("Sec-WebSocket-Protocol", "")));

        Assert.IsEmpty(offer.Names.ToList());
        Assert.IsFalse(offer.IsWellFormed);
    }

    [TestMethod]
    [DataRow("wamp.2.json", true)]
    [DataRow("v12.stomp", true)]
    [DataRow("graphql-transport-ws", true)]
    [DataRow("a!#$%&'*+-.^_`|~9", true)]
    [DataRow("two words", false)]
    [DataRow("quoted\"", false)]
    [DataRow("semi;colon", false)]
    [DataRow("café", false)]
    public void Read_Element_IsWellFormedWhenItIsAToken(string element, bool isToken)
    {
        var offer = WebSocketSubprotocolOffer.Read(UpgradeRequests.Head(replacements: ("Sec-WebSocket-Protocol", element)));

        Assert.AreEqual(isToken, offer.IsWellFormed);
    }

    [TestMethod]
    public void Read_NullHead_Throws() =>
        Assert.Throws<ArgumentNullException>(() => WebSocketSubprotocolOffer.Read(null!));

    [TestMethod]
    public void Choose_TheFirstNameInTheClientsOrderThatIsServed_RegardlessOfTheSetsOrder()
    {
        var set = new WebSocketSubprotocolSet([new NamedSubprotocol("b"), new NamedSubprotocol("a")]);

        var chosen = set.Choose(["x", "a", "b"]);

        Assert.AreEqual("a", chosen!.Name);
    }

    [TestMethod]
    public void Choose_NothingServed_IsNull()
    {
        var set = new WebSocketSubprotocolSet([new NamedSubprotocol("a")]);

        Assert.IsNull(set.Choose(["A", "x"]));
        Assert.IsNull(set.Choose([]));
    }

    [TestMethod]
    public void New_TwoWithTheSameName_KeepsTheFirst()
    {
        var first = new NamedSubprotocol("a");
        var set = new WebSocketSubprotocolSet([first, new NamedSubprotocol("a")]);

        Assert.AreEqual(1, set.Count);
        Assert.AreSame(first, set.Choose(["a"]));
    }

    [TestMethod]
    public void New_NullSubprotocols_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new WebSocketSubprotocolSet(null!));

    [TestMethod]
    public void Choose_NullOffer_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new WebSocketSubprotocolSet([]).Choose(null!));

    private sealed class NamedSubprotocol(string name) : IWebSocketSubprotocol
    {
        public string Name => name;

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context) =>
            throw new NotSupportedException();
    }
}
