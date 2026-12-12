using Surl.Hpack;

namespace Surl.Http2;

[TestClass]
public sealed class Http2RequestHeadMappingTests
{
    [TestMethod]
    public void Map_WellFormedGet_GivesItsMethodTargetAuthorityAndRegularFields()
    {
        var fields = Fields(":method GET", ":scheme http", ":authority example", ":path /a?b", "accept */*", "content-length 3", "expect 100-Continue");

        var (head, malformation) = Http2RequestHeadMapping.Map(fields);

        Assert.IsNull(malformation);
        Assert.AreEqual("GET", head!.Method);
        Assert.AreEqual("/a?b", head.Target);
        Assert.AreEqual("http", head.Scheme);
        Assert.AreEqual("example", head.Authority);
        Assert.AreEqual(3L, head.ContentLength);
        Assert.IsTrue(head.ExpectsContinue);
        CollectionAssert.AreEqual(new[] { "accept", "content-length", "expect" }, head.Fields.Select(field => field.Key).ToArray());
    }

    [TestMethod]
    [DataRow("host example", "example")]
    [DataRow("accept */*", null)]
    public void Map_NoAuthority_TakesTheOneHostFieldOrNone(string field, string? authority)
    {
        var (head, _) = Http2RequestHeadMapping.Map(Fields(":method GET", ":scheme http", ":path /", field));

        Assert.AreEqual(authority, head!.Authority);
        Assert.IsNull(head.ContentLength);
        Assert.IsFalse(head.ExpectsContinue);
    }

    [TestMethod]
    public void Map_Connect_TargetsItsAuthority()
    {
        var (head, malformation) = Http2RequestHeadMapping.Map(Fields(":method CONNECT", ":authority example:443"));

        Assert.IsNull(malformation);
        Assert.AreEqual("example:443", head!.Target);
        Assert.IsNull(head.Scheme);
    }

    [TestMethod]
    [DataRow("accept */*|:method GET", "the pseudo-header field :method follows a regular field")]
    [DataRow(":method GET|:protocol websocket", "the pseudo-header field :protocol is not one a request may carry")]
    [DataRow(":method GET|:method GET", "the pseudo-header field :method is repeated")]
    [DataRow(":scheme http|:path /", "the request has no :method")]
    [DataRow(":method GET|:path /", "the request needs :scheme and a :path that is not empty")]
    [DataRow(":method GET|:scheme http", "the request needs :scheme and a :path that is not empty")]
    [DataRow(":method CONNECT", "a CONNECT request needs :authority and may carry neither :scheme nor :path")]
    [DataRow(":method CONNECT|:authority a|:scheme http", "a CONNECT request needs :authority and may carry neither :scheme nor :path")]
    [DataRow(":method CONNECT|:authority a|:path /", "a CONNECT request needs :authority and may carry neither :scheme nor :path")]
    [DataRow(":method GET|:scheme http|:path /|content-length 1x", "the content-length is not one number of decimal digits")]
    [DataRow(":method GET|:scheme http|:path /|content-length 1|content-length 2", "the content-length is not one number of decimal digits")]
    [DataRow(":method GET|:scheme http|:path /|content-length 99999999999999999999", "the content-length is not one number of decimal digits")]
    [DataRow(":method GET|:scheme http|:path /|connection close", "the connection-specific field connection is not allowed in HTTP/2 or HTTP/3")]
    [DataRow(":method GET|:scheme http|:path /|te gzip", "the connection-specific field te is not allowed in HTTP/2 or HTTP/3")]
    public void Map_MalformedRequest_NamesWhy(string fieldLines, string expected)
    {
        var (head, malformation) = Http2RequestHeadMapping.Map(Fields(fieldLines.Split('|')));

        Assert.IsNull(head);
        Assert.AreEqual(expected, malformation);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("User-Agent")]
    [DataRow("a b")]
    [DataRow("a\u007F")]
    [DataRow("café")]
    public void Map_FieldNameNotAllowed_IsMalformed(string name)
    {
        var fields = Fields(":method GET", ":scheme http", ":path /").Append(new HpackHeaderField(name, "x")).ToArray();

        var (_, malformation) = Http2RequestHeadMapping.Map(fields);

        Assert.AreEqual("a field name is empty or holds an uppercase letter or a character a field name may not", malformation);
    }

    [TestMethod]
    [DataRow("a\0b")]
    [DataRow("a\rb")]
    [DataRow("a\nb")]
    [DataRow(" a")]
    [DataRow("a\t")]
    public void Map_FieldValueNotAllowed_IsMalformed(string value)
    {
        var fields = Fields(":method GET", ":scheme http", ":path /").Append(new HpackHeaderField("x", value)).ToArray();

        var (_, malformation) = Http2RequestHeadMapping.Map(fields);

        Assert.AreEqual("the x field's value holds NUL, CR or LF, or starts or ends with whitespace", malformation);
    }

    [TestMethod]
    [DataRow(":method", "\0")]
    [DataRow(":method", "\r")]
    [DataRow(":method", "\n")]
    [DataRow(":scheme", "\0")]
    [DataRow(":scheme", "\r")]
    [DataRow(":scheme", "\n")]
    [DataRow(":authority", "\0")]
    [DataRow(":authority", "\r")]
    [DataRow(":authority", "\n")]
    [DataRow(":path", "\0")]
    [DataRow(":path", "\r")]
    [DataRow(":path", "\n")]
    public void Map_PseudoHeaderValueHoldingNulCrOrLf_IsMalformed(string name, string character)
    {
        var fields = Fields(":method GET", ":scheme http", ":authority example", ":path /")
            .Select(field => field.Name == name ? new HpackHeaderField(name, $"a{character}b") : field)
            .ToArray();

        var (head, malformation) = Http2RequestHeadMapping.Map(fields);

        Assert.IsNull(head);
        Assert.AreEqual($"the pseudo-header field {name}'s value holds NUL, CR or LF", malformation);
    }

    [TestMethod]
    public void Map_TeTrailersAndAnEmptyValue_AreAllowed()
    {
        var (head, _) = Http2RequestHeadMapping.Map(Fields(":method GET", ":scheme http", ":path /", "te trailers", "x "));

        Assert.IsNotNull(head);
    }

    // RFC 8441 sections 4 and 5: :protocol with :scheme, :path and :authority; the target is the :path, not a tunnel destination.
    [TestMethod]
    public void Map_ExtendedConnectAllowed_GivesItsProtocolAndPathAsTarget()
    {
        var (head, malformation) = Http2RequestHeadMapping.Map(Fields(":method CONNECT", ":protocol websocket", ":scheme https", ":path /chat", ":authority server.example.com"), allowsExtendedConnect: true);

        Assert.IsNull(malformation);
        Assert.AreEqual("websocket", head!.Protocol);
        Assert.AreEqual("/chat", head.Target);
        Assert.AreEqual("https", head.Scheme);
        Assert.AreEqual("server.example.com", head.Authority);
    }

    [TestMethod]
    public void Map_ProtocolNotAllowed_IsMalformedAndAPlainRequestHasNoProtocol()
    {
        var (refused, malformation) = Http2RequestHeadMapping.Map(Fields(":method CONNECT", ":protocol websocket", ":scheme https", ":path /", ":authority a"));
        var (plain, _) = Http2RequestHeadMapping.Map(Fields(":method GET", ":scheme http", ":path /"), allowsExtendedConnect: true);

        Assert.IsNull(refused);
        Assert.AreEqual("the pseudo-header field :protocol is not one a request may carry", malformation);
        Assert.IsNull(plain!.Protocol);
    }

    [TestMethod]
    [DataRow(":method GET|:protocol websocket|:scheme https|:path /|:authority a", "the :protocol pseudo-header field is for a CONNECT request only")]
    [DataRow(":method CONNECT|:protocol websocket|:path /|:authority a", "an extended CONNECT request needs :scheme, a :path that is not empty and :authority")]
    [DataRow(":method CONNECT|:protocol websocket|:scheme https|:authority a", "an extended CONNECT request needs :scheme, a :path that is not empty and :authority")]
    [DataRow(":method CONNECT|:protocol websocket|:scheme https|:path /", "an extended CONNECT request needs :scheme, a :path that is not empty and :authority")]
    public void Map_ExtendedConnectAllowedButIncomplete_IsMalformed(string lines, string expected)
    {
        var (head, malformation) = Http2RequestHeadMapping.Map(Fields(lines.Split('|')), allowsExtendedConnect: true);

        Assert.IsNull(head);
        Assert.AreEqual(expected, malformation);
    }

    private static HpackHeaderField[] Fields(params string[] lines) =>
        lines.Select(line => line.Split(' ', 2)).Select(parts => new HpackHeaderField(parts[0], parts[1])).ToArray();
}
