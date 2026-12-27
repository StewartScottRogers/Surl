using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// One <see cref="MemcachedServer"/> and its cache on a manual clock, so that a test sends bytes on
/// one connection after another and reads what the server wrote, as UTF-8.
/// </summary>
internal sealed class MemcachedTestServer
{
    public MemcachedTestServer(
        bool anonymous = true, bool plaintext = true, bool accounts = true, long maxUploadBytes = 0)
    {
        Items = new MemcachedItems(Clock, Events, maxUploadBytes);
        Policy = new UnitTestMemcachedAuthenticationPolicy(plaintext, accounts);
        OptionalLoginPolicy = new UnitTestMemcachedAuthenticationPolicy(true, accounts);
        Server = new MemcachedServer(
            new MemcachedServerOptions { AllowsAnonymous = anonymous, AllowsPlaintextAuth = plaintext },
            Policy,
            OptionalLoginPolicy,
            Items,
            Clock);
    }

    public ManualTimeProvider Clock { get; } = new();

    public MemcachedItems Items { get; }

    public UnitTestMemcachedAuthenticationPolicy Policy { get; }

    public UnitTestMemcachedAuthenticationPolicy OptionalLoginPolicy { get; }

    public MemcachedServer Server { get; }

    public RecordingExchangeLog Log { get; } = new();

    public RecordingSurlEventPublisher Events { get; } = new();

    public IFaultPlan Faults { get; set; } = EmptyFaultPlan.Instance;

    public IIdleClock IdleClock { get; set; } = NoIdleClock.Instance;

    public ExchangeLimits Limits { get; set; } = ExchangeLimits.Default;

    public static InMemoryConnection Connection(string inbound, bool peerHalfCloses = true, TlsSession? tlsSession = null) =>
        new([Encoding.UTF8.GetBytes(inbound)], peerHalfClosesWhenExhausted: peerHalfCloses, initialTlsSession: tlsSession);

    public static string Written(InMemoryConnection connection) => Encoding.UTF8.GetString(connection.WrittenBytes);

    public ExchangeContext Context(CancellationToken cancellationToken) => new(
        7,
        new ListenUrl("memcached", "127.0.0.1", 11211).WithBoundPort(11211),
        new IPEndPoint(IPAddress.Loopback, 11211),
        new IPEndPoint(IPAddress.Loopback, 50000),
        Log,
        Clock,
        cancellationToken)
    {
        Limits = Limits,
        Events = Events,
        Faults = Faults,
        IdleClock = IdleClock,
    };

    /// <summary>Sends <paramref name="inbound"/> on a new connection the client then half-closes.</summary>
    public async Task<string> SendAsync(string inbound, CancellationToken cancellationToken, TlsSession? tlsSession = null)
    {
        var connection = Connection(inbound, tlsSession: tlsSession);
        await Server.ServeAsync(connection, Context(cancellationToken));
        return Written(connection);
    }
}
