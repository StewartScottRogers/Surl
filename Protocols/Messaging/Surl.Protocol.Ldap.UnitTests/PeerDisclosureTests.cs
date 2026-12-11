using System.Formats.Asn1;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ldap.LdapRequestBytes;
using static Surl.Protocol.Ldap.LdapServerExchange;

namespace Surl.Protocol.Ldap;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the LDAP server (ldap, ldaps) plants a path, a user name, an exception message
/// and a version string behind its failure paths - a refused bind, a search of a base object that is not there,
/// an operation it does not know, an authentication policy that throws, and a message past the limit - and
/// sends the peer none of them.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(PasswordLoginVerdict.RefusedCredentials)]
    [DataRow(PasswordLoginVerdict.RefusedPlaintext)]
    [DataRow(PasswordLoginVerdict.RefusedAnonymous)]
    public async Task RefusedBind_SendsNoPlantedValue(PasswordLoginVerdict verdict)
    {
        var policy = new UnitTestAuthenticationPolicy(verdict, verdict);

        var connection = await RunAsync(policy, TestContext.CancellationToken, null, Message(1, SimpleBind(3, "cn=someone,dc=example,dc=com", "wrong")), Message(2, SimpleBind(3, string.Empty, string.Empty)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task SearchOfABaseObjectThatIsNotThere_SendsNoPlantedValue()
    {
        var policy = new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted);

        var connection = await RunAsync(
            policy, TestContext.CancellationToken, null, Message(1, SimpleBind(3, "cn=alice,dc=example,dc=com", "secret")), Message(2, Search(Present("objectClass"), baseObject: "dc=missing,dc=nowhere", scope: 0)));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ExtendedOperationItDoesNotKnow_SendsNoPlantedValue()
    {
        var policy = new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted);
        Action<AsnWriter> unknownExtended = writer =>
        {
            using var extended = writer.PushSequence(LdapTags.ExtendedRequest);
            Text(writer, "1.2.3.4.5", LdapTags.Context(0));
        };

        var connection = await RunAsync(policy, TestContext.CancellationToken, null, Message(1, unknownExtended), Message(2, Raw("42 00")));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task AuthenticationPolicyThatThrowsPlantedText_SendsNoPlantedValue()
    {
        var connection = new InMemoryConnection([new ReadOnlyMemory<byte>(Message(1, SimpleBind(3, "cn=alice,dc=example,dc=com", "secret")))]);

        try
        {
            await Server(new ThrowingAuthenticationPolicy()).ServeAsync(connection, Context(TestContext.CancellationToken));
        }
        catch (InvalidOperationException)
        {
            // The fault may reach the host, which closes the connection; what matters is what the peer was sent.
        }

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task MessagePastTheLimit_SendsNoPlantedValue()
    {
        var bind = Message(1, SimpleBind(3, "cn=alice,dc=example,dc=com", "secret"));
        var connection = new InMemoryConnection([bind]);
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 20 };

        await Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(TestContext.CancellationToken, limits: limits));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task MalformedMessage_SendsNoPlantedValue()
    {
        var connection = await RunAsync(
            new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted), TestContext.CancellationToken, null, [0x30, 0x03, 0x02, 0x01, 0x05]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
    }

    private sealed class ThrowingAuthenticationPolicy : IAuthenticationPolicy
    {
        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(PlantedPeerSecrets.ExceptionMessage + PlantedPeerSecrets.WindowsPath + PlantedPeerSecrets.UserName);

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => throw new NotSupportedException();
    }
}
