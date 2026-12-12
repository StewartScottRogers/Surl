using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The answers of ADR-0216 decision 3 and the <c>Proxy-Status</c> field of RFC 9209.</summary>
[TestClass]
public sealed class MasqueProxyStatusTests
{
    [TestMethod]
    [DataRow(OriginConnectionFailure.NotAllowed, "403", "destination_ip_prohibited")]
    [DataRow(OriginConnectionFailure.HostNotFound, "502", "destination_not_found")]
    [DataRow(OriginConnectionFailure.Unreachable, "502", "destination_ip_unroutable")]
    [DataRow(OriginConnectionFailure.Refused, "502", "destination_ip_unroutable")]
    [DataRow(OriginConnectionFailure.TimedOut, "504", "connection_timeout")]
    [DataRow((OriginConnectionFailure)99, "502", "destination_ip_unroutable")]
    public void ForFailure_EachSeamFailure_HasItsStatusAndErrorType(OriginConnectionFailure failure, string status, string errorType)
    {
        var fields = MasqueProxyStatus.ForFailure(failure);

        Assert.AreEqual(2, fields.Length);
        Assert.AreEqual(status, fields[0].Value);
        Assert.AreEqual("proxy-status", fields[1].Name);
        Assert.AreEqual($"surl; error={errorType}", fields[1].Value);
    }

    [TestMethod]
    public void Plain_AStatus_CarriesNoProxyStatus()
    {
        var fields = MasqueProxyStatus.Plain(407);

        Assert.AreEqual(1, fields.Length);
        Assert.AreEqual(":status", fields[0].Name);
        Assert.AreEqual("407", fields[0].Value);
    }

    [TestMethod]
    public void MethodNotAllowed_Answers405WithAllowConnect()
    {
        var fields = MasqueProxyStatus.MethodNotAllowed();

        CollectionAssert.AreEqual(
            new[] { ":status=405", "allow=CONNECT", "proxy-status=surl; error=http_request_error" },
            fields.Select(field => $"{field.Name}={field.Value}").ToArray());
    }
}
