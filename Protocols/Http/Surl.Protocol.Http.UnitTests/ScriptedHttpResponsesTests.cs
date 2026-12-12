using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>The scripted routes and the requests they answered (ADR-0201).</summary>
[TestClass]
public sealed class ScriptedHttpResponsesTests
{
    [TestMethod]
    [DataRow("/a", "/a", true)]
    [DataRow("/a", "/a/b", false)]
    [DataRow("/a/*", "/a/b/c", true)]
    [DataRow("/a/*", "/a", false)]
    [DataRow("/*/items/*", "/x/items/7", true)]
    [DataRow("/*/items/*", "/x/item/7", false)]
    [DataRow("*", "/anything", true)]
    [DataRow("/a*b", "/axxbxb", true)]
    [DataRow("/a*b", "/axxbx", false)]
    [DataRow("/a**", "/a", true)]
    public void Match_PathPattern_MatchesAsDocumented(string pattern, string path, bool expected)
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("*", pattern, 200, null, null, null, null, false);

        Assert.AreEqual(expected, responses.Match("GET", path) is not null);
    }

    [TestMethod]
    public void Match_FirstRouteAddedThatMatchesWins_AndATimesCountRunsOut()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/a", 201, null, null, null, 1, false);
        responses.Add("GET", "/a", 202, null, null, null, null, false);

        Assert.AreEqual(201, responses.Match("GET", "/a")!.Status);
        Assert.AreEqual(202, responses.Match("GET", "/a")!.Status);
        Assert.AreEqual(202, responses.Match("HEAD", "/a")!.Status);
        Assert.IsNull(responses.Match("POST", "/a"));
        Assert.AreEqual(0, responses.Routes[0].Remaining);
    }

    [TestMethod]
    public void Reset_DropsRoutesAndRequestsExceptKeptOnesWhichGetTheirCountBack()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/a", 200, null, null, null, 2, true);
        responses.Add("GET", "/b", 200, null, null, null, null, false);
        responses.Match("GET", "/a");
        responses.Record(new ScriptedHttpRequest("r1", "GET", "/a", [], [], false));

        responses.Reset();

        Assert.AreEqual(("r1", 2), (responses.Routes.Single().Route.Id, responses.Routes.Single().Remaining));
        Assert.IsEmpty(responses.Requests);
    }

    [TestMethod]
    public void Restore_PutsBackRoutesRequestsAndTheirCounts()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/a", 200, "body", null, null, 3, false);
        responses.Match("GET", "/a");
        responses.Record(new ScriptedHttpRequest("r1", "GET", "/a", [], [1, 2], false));
        var (restore, byteCount) = responses.TakeSnapshot();
        responses.Reset();
        responses.Add("GET", "/z", 200, null, null, null, null, false);

        restore();

        Assert.AreEqual(6, byteCount);
        Assert.AreEqual(("r1", 2), (responses.Routes.Single().Route.Id, responses.Routes.Single().Remaining));
        Assert.ContainsSingle(responses.Requests);
        Assert.AreEqual("r2", responses.Add("GET", "/n", 200, null, null, null, null, false).Id);
    }

    [TestMethod]
    public void Record_PastTheBound_DropsTheOldest()
    {
        var responses = new ScriptedHttpResponses();
        for (var index = 0; index <= ScriptedHttpResponses.MaxRecordedRequests; index++)
        {
            responses.Record(new ScriptedHttpRequest("r1", "GET", "/" + index, [], [], false));
        }

        Assert.HasCount(ScriptedHttpResponses.MaxRecordedRequests, responses.Requests);
        Assert.AreEqual("/1", responses.Requests[0].Target);
    }

    [TestMethod]
    public void Add_KeepsEveryHeaderInOrderAndDefaultsTheContentType()
    {
        var route = new ScriptedHttpResponses().Add("get", "/a", 200, "x", null, "A: 1\r\nB:2\n", null, false);

        Assert.AreEqual("GET", route.Method);
        CollectionAssert.AreEqual(new KeyValuePair<string, string>[] { new("A", "1"), new("B", "2") }, route.Headers.ToArray());
        Assert.IsNull(route.ContentType);
    }

    [TestMethod]
    [DataRow("", "/a", 200, null, null, null, null)]
    [DataRow("GET ME", "/a", 200, null, null, null, null)]
    [DataRow("GET", "a", 200, null, null, null, null)]
    [DataRow("GET", "/a b", 200, null, null, null, null)]
    [DataRow("GET", "/a?x", 200, null, null, null, null)]
    [DataRow("GET", "/a", 199, null, null, null, null)]
    [DataRow("GET", "/a", 600, null, null, null, null)]
    [DataRow("GET", "/a", 204, "body", null, null, null)]
    [DataRow("GET", "/a", 200, null, "a\nb", null, null)]
    [DataRow("GET", "/a", 200, null, null, "NoColon", null)]
    [DataRow("GET", "/a", 200, null, null, "Content-Length: 5", null)]
    [DataRow("GET", "/a", 200, null, null, "X: a\0b", null)]
    [DataRow("GET", "/a", 200, null, null, null, 0)]
    public void Add_WhatARouteCannotHold_IsAnArgumentException(string method, string path, int status, string? body, string? contentType, string? headers, int? times)
    {
        var responses = new ScriptedHttpResponses();

        Assert.ThrowsExactly<ArgumentException>(() => responses.Add(method, path, status, body, contentType, headers, times, false));
        Assert.IsEmpty(responses.Routes);
    }

    [TestMethod]
    public void AddBytesBody_BytesThatAreNotUtf8_AreKeptExactlyAndCopied()
    {
        var responses = new ScriptedHttpResponses();
        byte[] given = [0x00, 0xFF, 0x80, 0xC3];

        var route = responses.AddBytesBody("get", "/a", 200, given, "application/octet-stream", null, null, false);
        given[0] = 7;

        CollectionAssert.AreEqual(new byte[] { 0x00, 0xFF, 0x80, 0xC3 }, route.Body.ToArray());
    }

    [TestMethod]
    public void AddBytesBody_BodyPastTheBoundOrFor204_IsRefusedWithTheTextFormsMessage()
    {
        var responses = new ScriptedHttpResponses();
        var tooLong = new byte[ScriptedHttpResponses.MaxResponseBodyBytes + 1];

        var longMessage = Assert.ThrowsExactly<ArgumentException>(() => responses.AddBytesBody("GET", "/a", 200, tooLong, null, null, null, false));
        var textLongMessage = Assert.ThrowsExactly<ArgumentException>(() => responses.Add("GET", "/a", 200, new string((char)120, tooLong.Length), null, null, null, false));
        var noBody = Assert.ThrowsExactly<ArgumentException>(() => responses.AddBytesBody("GET", "/a", 204, new byte[] { 1 }, null, null, null, false));
        var textNoBody = Assert.ThrowsExactly<ArgumentException>(() => responses.Add("GET", "/a", 204, "x", null, null, null, false));

        Assert.AreEqual(textLongMessage.Message, longMessage.Message);
        Assert.AreEqual(textNoBody.Message, noBody.Message);
        Assert.IsEmpty(responses.Routes);
    }

    [TestMethod]
    public void TakeSnapshot_ByteBody_RestoresUnchanged()
    {
        var responses = new ScriptedHttpResponses();
        byte[] body = [0x00, 0x00, 0x00, 0x00, 0x02, 0xFF, 0x80];
        responses.AddBytesBody("POST", "/a", 200, body, null, null, null, false);
        var (restore, _) = responses.TakeSnapshot();
        responses.Reset();

        restore();

        CollectionAssert.AreEqual(body, responses.Routes.Single().Route.Body.ToArray());
    }

    [TestMethod]
    public void Add_BodyPastTheBound_AndTooManyRoutes_AreRefused()
    {
        var responses = new ScriptedHttpResponses();

        Assert.ThrowsExactly<ArgumentException>(
            () => responses.Add("GET", "/a", 200, new string('x', ScriptedHttpResponses.MaxResponseBodyBytes + 1), null, null, null, false));
        for (var index = 0; index < ScriptedHttpResponses.MaxRoutes; index++)
        {
            responses.Add("GET", "/a", 200, null, null, null, null, false);
        }

        Assert.ThrowsExactly<ArgumentException>(() => responses.Add("GET", "/a", 200, null, null, null, null, false));
    }

    [TestMethod]
    public void Add_NullArguments_AreRefused()
    {
        var responses = new ScriptedHttpResponses();

        Assert.ThrowsExactly<ArgumentNullException>(() => responses.Add(null!, "/a", 200, null, null, null, null, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => responses.Add("GET", null!, 200, null, null, null, null, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => responses.Record(null!));
    }

    private static HttpInterimResponse EarlyHints(params (string Name, string Value)[] fields) => new(new HttpStatus(103, "Early Hints"), [.. fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))]);

    [TestMethod]
    public void Add_InterimResponses_AreKeptInOrderAndTrimmed()
    {
        var responses = new ScriptedHttpResponses();
        var hints = EarlyHints(("Link", " </a.css>; rel=preload "));
        var route = responses.Add("GET", "/a", 200, null, null, null, null, false, [hints, new HttpInterimResponse(new HttpStatus(102, "Processing"), [])]);

        var interim = route.InterimResponses!;
        Assert.HasCount(2, interim);
        Assert.AreEqual(103, interim[0].Status.Code);
        Assert.AreEqual("Link: </a.css>; rel=preload", $"{interim[0].Fields[0].Key}: {interim[0].Fields[0].Value}");
        Assert.AreEqual(102, interim[1].Status.Code);
        Assert.IsNull(responses.Add("GET", "/b", 200, null, null, null, null, false, []).InterimResponses);
        Assert.IsNull(responses.Add("GET", "/c", 200, null, null, null, null, false, null).InterimResponses);
    }

    [TestMethod]
    public void Add_InterimResponses_SurviveSnapshotAndRestore()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/a", 200, null, null, null, null, false, [EarlyHints(("Link", "</a>"))]);
        var (restore, _) = responses.TakeSnapshot();
        responses.Reset();
        Assert.IsEmpty(responses.Routes);

        restore();

        Assert.AreEqual(103, responses.Routes.Single().Route.InterimResponses!.Single().Status.Code);
    }

    [TestMethod]
    public void Add_InterimResponsesARouteCannotHold_AreRefusedNamingInterimAndTheCause()
    {
        var responses = new ScriptedHttpResponses();
        var tooMany = Enumerable.Repeat(EarlyHints(), ScriptedHttpResponses.MaxInterimResponses + 1).ToList();
        var tooManyFields = EarlyHints([.. Enumerable.Range(0, ScriptedHttpResponses.MaxInterimFields + 1).Select(index => ("X-" + index, "v"))]);
        var tooLong = EarlyHints(("Link", new string('x', ScriptedHttpResponses.MaxInterimCharacters)));
        (IReadOnlyList<HttpInterimResponse> Interim, string Cause)[] cases =
        [
            (tooMany, "more than the 8"),
            ([new HttpInterimResponse(new HttpStatus(101, "Switching Protocols"), [])], "101"),
            ([new HttpInterimResponse(new HttpStatus(99, "x"), [])], "outside 100 to 199"),
            ([new HttpInterimResponse(new HttpStatus(200, "OK"), [])], "outside 100 to 199"),
            ([tooManyFields], "17 fields"),
            ([EarlyHints(("Bad Name", "v"))], "bad name"),
            ([EarlyHints(("", "v"))], "bad name"),
            ([EarlyHints(("Content-Length", "0"))], "Content-Length"),
            ([EarlyHints(("upgrade", "h2c"))], "upgrade"),
            ([EarlyHints(("Link", "a\r\nb"))], "one line of text"),
            ([tooLong], "characters"),
            ([null!], "missing"),
        ];

        foreach (var (interim, cause) in cases)
        {
            var error = Assert.ThrowsExactly<ArgumentException>(() => responses.Add("GET", "/a", 200, null, null, null, null, false, interim));
            Assert.AreEqual("interim", error.ParamName);
            Assert.Contains(cause, error.Message);
        }

        Assert.IsEmpty(responses.Routes);
    }
}
