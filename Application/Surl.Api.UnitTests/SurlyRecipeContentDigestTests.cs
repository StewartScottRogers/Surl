using System.Security.Cryptography;
using System.Text;

namespace Surl.Api;

/// <summary>
/// Recipe (BL-2899): the Surly book's content-digest recipe serves one file whose <c>Content-Digest</c> and
/// <c>Repr-Digest</c> match its body on one path and do not on another, through <see cref="SurlServerOptions"/> alone
/// (<see cref="SurlServerOptions.ResponseHeaders"/>, ADR-0209), with no <c>HttpListener</c>. The digest values are
/// computed here from the served bytes as RFC 9530 sections 2 and 3 say: <c>sha-256=:&lt;base64&gt;:</c>.
/// </summary>
public sealed partial class SurlServerTests
{
    private static readonly byte[] DigestReport = Encoding.UTF8.GetBytes("{\"status\": \"green\", \"checked\": 42}\n");

    private static string Sha256Field(byte[] body) => "sha-256=:" + Convert.ToBase64String(SHA256.HashData(body)) + ":";

    [TestMethod]
    public async Task StartAsync_DigestFieldsChosenPerPath_ServeOneRightAndOneWrongForTheSameBody()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "GET /report.json HTTP/1.1\r\nHost: x\r\n\r\n" +
            "GET /report-changed.json HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        var seams = new ApiTestSeams(new FakeListenerFactory { ConnectionToAccept = connection });
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.Files["report.json"] = DigestReport;
        options.Files["report-changed.json"] = DigestReport;
        var right = Sha256Field(DigestReport);
        var wrong = Sha256Field(Encoding.UTF8.GetBytes("a report from yesterday"));
        options.ResponseHeaders.Add($"/report.json=Content-Digest: {right}");
        options.ResponseHeaders.Add($"/report.json=Repr-Digest: {right}");
        options.ResponseHeaders.Add($"/report-changed.json=Content-Digest: {wrong}");
        options.ResponseHeaders.Add($"/report-changed.json=Repr-Digest: {wrong}");

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        var reply = Encoding.UTF8.GetString(connection.WrittenToClient);
        var answers = reply.Split("HTTP/1.1 ", StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(2, answers);
        var body = Encoding.UTF8.GetString(DigestReport);
        foreach (var answer in answers)
        {
            StringAssert.StartsWith(answer, "200 OK\r\n");
            StringAssert.EndsWith(answer, "\r\n\r\n" + body);
        }

        StringAssert.Contains(answers[0], $"Content-Digest: {right}\r\n");
        StringAssert.Contains(answers[0], $"Repr-Digest: {right}\r\n");
        StringAssert.Contains(answers[1], $"Content-Digest: {wrong}\r\n");
        StringAssert.Contains(answers[1], $"Repr-Digest: {wrong}\r\n");
        Assert.AreEqual(Sha256Field(DigestReport), right);
        Assert.AreNotEqual(Sha256Field(DigestReport), wrong);
        StringAssert.Matches(right, new System.Text.RegularExpressions.Regex("^sha-256=:[A-Za-z0-9+/]{43}=:$"));
    }
}
