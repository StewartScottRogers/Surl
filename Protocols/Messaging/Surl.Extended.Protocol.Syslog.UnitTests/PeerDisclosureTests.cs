using System.Net;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the syslog collector plants a path, a user name, an exception message and a version
/// string behind its failure paths and sends the sender none of them. It sends the sender nothing at all
/// (ADR-0232 decision 4), so each case asserts that not one byte was written.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedText_WritesNothingToTheSender()
    {
        using var exchange = new SyslogExchange { Faults = new ThrowingFaultPlan() };
        var connection = new InMemoryConnection([new ReadOnlyMemory<byte>("<13>1 - - - - - -\n"u8.ToArray())]);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new SyslogConnectionProtocolServer(exchange.Bus).ServeAsync(connection, exchange.Context));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes));
        Assert.IsEmpty(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ReadThatThrowsPlantedText_WritesNothingToTheSender()
    {
        using var exchange = new SyslogExchange();
        var connection = new ScriptedConnection([])
        {
            AtTheEnd = _ => throw new IOException(PlantedPeerSecrets.PosixPath + " " + PlantedPeerSecrets.UserName),
        };

        // A write would throw InvalidOperationException, so ending without one shows none was made.
        await new SyslogConnectionProtocolServer(exchange.Bus).ServeAsync(connection, exchange.Context);
    }

    [TestMethod]
    public async Task MessageTheFullBusRefuses_WritesNothingToTheSender()
    {
        using var exchange = new SyslogExchange(new MessageBus.MessageBus(TimeProvider.System, maxMessageBytes: 1));
        var connection = new InMemoryConnection([new ReadOnlyMemory<byte>("<13>1 - - - - - -\n"u8.ToArray())]);

        await new SyslogConnectionProtocolServer(exchange.Bus).ServeAsync(connection, exchange.Context);

        Assert.IsEmpty(connection.WrittenBytes);
    }

    private sealed class ThrowingFaultPlan : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(PlantedPeerSecrets.ExceptionMessage + PlantedPeerSecrets.WindowsPath);
    }
}
