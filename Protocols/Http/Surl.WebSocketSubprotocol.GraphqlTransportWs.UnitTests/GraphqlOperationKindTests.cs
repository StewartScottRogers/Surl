namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

[TestClass]
public sealed class GraphqlOperationKindTests
{
    [TestMethod]
    [DataRow("subscription { a }", true)]
    [DataRow("subscription", true)]
    [DataRow("  \n, subscription OnA { a }", true)]
    [DataRow("# a comment\nsubscription { a }", true)]
    [DataRow("﻿subscription { a }", true)]
    [DataRow("subscriptions { a }", false)]
    [DataRow("subscription_x { a }", false)]
    [DataRow("subscript", false)]
    [DataRow("query { a }", false)]
    [DataRow("mutation { a }", false)]
    [DataRow("{ a }", false)]
    [DataRow("# only a comment", false)]
    [DataRow("", false)]
    public void IsSubscription_ReadsTheFirstKeyword(string query, bool expected)
    {
        Assert.AreEqual(expected, GraphqlOperationKind.IsSubscription(query));
    }
}
