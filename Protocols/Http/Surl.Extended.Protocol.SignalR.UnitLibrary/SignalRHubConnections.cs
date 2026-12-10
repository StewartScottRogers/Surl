using System.Buffers.Text;
using System.Security.Cryptography;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The connections of one hub: every listener's connections share it, so a negotiate on one TCP
/// connection names the connection a WebSocket on another takes up (TransportProtocols.md
/// "negotiate"; ADR-0119, decisions 2 and 7).
/// </summary>
/// <remarks>
/// It holds at most <see cref="MaxConnections"/>; a negotiated connection not taken up by its
/// <see cref="SignalRNegotiatedConnection.ExpiresAt"/> is forgotten. A connection a WebSocket has
/// taken up is held until <see cref="End"/>, and counts toward the ceiling meanwhile.
/// </remarks>
/// <param name="timeProvider">The clock expiry is judged on.</param>
public sealed class SignalRHubConnections(TimeProvider timeProvider)
{
    /// <summary>
    /// The most connections a hub holds, negotiated and upgraded together: ADR-0006's connection ceiling.
    /// </summary>
    public const int MaxConnections = 1024;

    /// <summary>
    /// How long a stateful-reconnect connection waits for a new WebSocket after losing one (ADR-0119, decision 6).
    /// </summary>
    public static readonly TimeSpan ReconnectWindow = TimeSpan.FromSeconds(30);

    private const int IdBytes = 16;

    private readonly Lock gate = new();
    private readonly Dictionary<string, SignalRNegotiatedConnection> suspended = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SignalRNegotiatedConnection> negotiated = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SignalRNegotiatedConnection> upgraded = new(StringComparer.Ordinal);
    private readonly List<ISignalRBroadcastReceiver> receivers = [];

    /// <summary>
    /// How many connections the hub holds now, the expired ones forgotten first.
    /// </summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                ForgetExpired();

                return negotiated.Count + upgraded.Count + suspended.Count;
            }
        }
    }

    /// <summary>
    /// Finds the connection a WebSocket upgrade's <c>id</c> names and hands it to the upgrade, or a
    /// new connection when it names none (TransportProtocols.md: "the client is not required to use
    /// the negotiate request").
    /// </summary>
    /// <param name="upgradeId">The query's <c>id</c>, or <see langword="null"/> when it has none.</param>
    /// <param name="accountName">The account the upgrade was judged as, or <see langword="null"/> for the anonymous caller.</param>
    /// <param name="connection">The connection taken up, or <see langword="null"/> when the outcome is a refusal.</param>
    /// <returns>Whether the connection was taken up, and if not, why.</returns>
    public SignalRUpgradeOutcome TakeUp(string? upgradeId, string? accountName, out SignalRNegotiatedConnection? connection)
    {
        connection = null;
        lock (gate)
        {
            ForgetExpired();
            if (upgradeId is null)
            {
                return TakeUpNew(accountName, out connection);
            }

            if (upgraded.ContainsKey(upgradeId))
            {
                return SignalRUpgradeOutcome.AlreadyTakenUp;
            }

            var isResumption = suspended.TryGetValue(upgradeId, out var found);
            if (!isResumption && !negotiated.TryGetValue(upgradeId, out found))
            {
                return SignalRUpgradeOutcome.NotFound;
            }

            if (found!.AccountName != accountName)
            {
                return SignalRUpgradeOutcome.NegotiatedByAnotherCaller;
            }

            negotiated.Remove(upgradeId);
            suspended.Remove(upgradeId);
            upgraded.Add(upgradeId, found!);
            connection = found;

            return SignalRUpgradeOutcome.TakenUp;
        }
    }

    /// <summary>
    /// Finds a connection a transport has already taken up, for the request that follows on it: an HTTP
    /// Post, a Long Polling poll or a <c>DELETE</c>.
    /// </summary>
    /// <param name="upgradeId">The query's <c>id</c>.</param>
    /// <param name="accountName">The account the request was judged as, or <see langword="null"/> for the anonymous caller.</param>
    /// <param name="connection">The connection, or <see langword="null"/> when the outcome is a refusal.</param>
    /// <returns><see cref="SignalRUpgradeOutcome.TakenUp"/> when found, <see cref="SignalRUpgradeOutcome.NotFound"/> for an unknown or ended one, <see cref="SignalRUpgradeOutcome.NegotiatedByAnotherCaller"/> for one another account holds.</returns>
    public SignalRUpgradeOutcome FindTakenUp(string upgradeId, string? accountName, out SignalRNegotiatedConnection? connection)
    {
        lock (gate)
        {
            upgraded.TryGetValue(upgradeId, out connection);
        }

        if (connection is null)
        {
            return SignalRUpgradeOutcome.NotFound;
        }

        if (connection.AccountName == accountName)
        {
            return SignalRUpgradeOutcome.TakenUp;
        }

        connection = null;

        return SignalRUpgradeOutcome.NegotiatedByAnotherCaller;
    }

    /// <summary>
    /// Forgets a connection whose WebSocket has ended, so its <c>id</c> is then <c>404</c>.
    /// </summary>
    /// <param name="connection">The connection <see cref="TakeUp"/> handed out.</param>
    public void End(SignalRNegotiatedConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        lock (gate)
        {
            upgraded.Remove(connection.UpgradeId);
        }
    }

    /// <summary>
    /// Keeps a stateful-reconnect connection whose WebSocket was lost for <see cref="ReconnectWindow"/>,
    /// so an upgrade with the same <c>id</c> by the same caller resumes it; after that its <c>id</c>
    /// is <c>404</c>.
    /// </summary>
    /// <param name="connection">The connection <see cref="TakeUp"/> handed out; it must have a <see cref="SignalRNegotiatedConnection.Reconnect"/>.</param>
    public void Suspend(SignalRNegotiatedConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        lock (gate)
        {
            upgraded.Remove(connection.UpgradeId);
            connection.Reconnect!.MarkSuspended();
            suspended[connection.UpgradeId] = connection with { ExpiresAt = timeProvider.GetUtcNow() + ReconnectWindow };
        }
    }

    /// <summary>
    /// Adds a connection that has finished its handshake to those <see cref="Broadcast"/> reaches.
    /// </summary>
    /// <param name="receiver">The connection.</param>
    internal void Join(ISignalRBroadcastReceiver receiver)
    {
        lock (gate)
        {
            receivers.Add(receiver);
        }
    }

    /// <summary>
    /// Removes a connection from those <see cref="Broadcast"/> reaches; one never joined is ignored.
    /// </summary>
    /// <param name="receiver">The connection.</param>
    internal void Leave(ISignalRBroadcastReceiver receiver)
    {
        lock (gate)
        {
            receivers.Remove(receiver);
        }
    }

    /// <summary>
    /// Hands <paramref name="invocation"/> to every connection that has joined, in the order they joined
    /// (ADR-0119, decision 1: the caller included); each writes it in its own encoding.
    /// </summary>
    /// <param name="invocation">The broadcast Invocation.</param>
    internal void Broadcast(HubInvocation invocation)
    {
        ISignalRBroadcastReceiver[] joined;
        lock (gate)
        {
            joined = [.. receivers];
        }

        foreach (var receiver in joined)
        {
            receiver.ReceiveBroadcast(invocation);
        }
    }

    /// <summary>
    /// Forgets every negotiated, taken-up and suspended connection and ends every one past its handshake with
    /// the farewell, so a broadcast afterwards reaches none of them.
    /// </summary>
    internal void EndAll()
    {
        ISignalRBroadcastReceiver[] joined;
        lock (gate)
        {
            joined = [.. receivers];
            negotiated.Clear();
            upgraded.Clear();
            suspended.Clear();
        }

        foreach (var receiver in joined)
        {
            receiver.EndForReset();
        }
    }

    private SignalRUpgradeOutcome TakeUpNew(string? accountName, out SignalRNegotiatedConnection? connection)
    {
        connection = null;
        if (negotiated.Count + upgraded.Count + suspended.Count >= MaxConnections)
        {
            return SignalRUpgradeOutcome.HubFull;
        }

        connection = new SignalRNegotiatedConnection(NewId(), NewId(), accountName, DateTimeOffset.MaxValue);
        upgraded.Add(connection.UpgradeId, connection);

        return SignalRUpgradeOutcome.TakenUp;
    }

    /// <summary>
    /// Promises a new connection to the caller a negotiate request came from.
    /// </summary>
    /// <param name="accountName">The account that negotiated, or <see langword="null"/> for the anonymous caller.</param>
    /// <param name="sendsConnectionToken">Whether the response is version 1, which carries a <c>connectionToken</c>.</param>
    /// <param name="upgradeWindow">
    /// How long the connection waits for its upgrade: <c>--head-timeout</c>;
    /// <see cref="Timeout.InfiniteTimeSpan"/> means it never expires.
    /// </param>
    /// <returns>The connection, or <see langword="null"/> when the hub is full.</returns>
    /// <param name="isStateful">Whether the negotiate asked for stateful reconnect, so the connection survives a lost WebSocket.</param>
    /// <param name="identifiers">
    /// The seedable source a <c>connectionId</c> is drawn from when a <c>connectionToken</c> is also issued, since
    /// it then admits nobody (ADR-0124, decision 6); a token, and a <c>connectionId</c> that is the upgrade id, stay on
    /// <see cref="RandomNumberGenerator"/>.
    /// </param>
    public SignalRNegotiatedConnection? Negotiate(
        string? accountName, bool sendsConnectionToken, TimeSpan upgradeWindow, IIdentifierRandom identifiers, bool isStateful = false)
    {
        ArgumentNullException.ThrowIfNull(identifiers);

        var now = timeProvider.GetUtcNow();
        var expiresAt = upgradeWindow == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : now + upgradeWindow;
        lock (gate)
        {
            ForgetExpired();
            if (negotiated.Count + upgraded.Count + suspended.Count >= MaxConnections)
            {
                return null;
            }

            var connection = new SignalRNegotiatedConnection(
                sendsConnectionToken ? NewSeedableId(identifiers) : NewId(),
                sendsConnectionToken ? NewId() : null,
                accountName,
                expiresAt,
                isStateful ? new SignalRReconnectState() : null);
            negotiated.Add(connection.UpgradeId, connection);

            return connection;
        }
    }

    private static string NewId() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(IdBytes));

    private static string NewSeedableId(IIdentifierRandom identifiers)
    {
        Span<byte> bytes = stackalloc byte[IdBytes];
        identifiers.NextBytes(bytes);

        return Base64Url.EncodeToString(bytes);
    }

    private void ForgetExpired()
    {
        var now = timeProvider.GetUtcNow();
        ForgetExpired(negotiated, now);
        ForgetExpired(suspended, now);
    }

    private static void ForgetExpired(Dictionary<string, SignalRNegotiatedConnection> waiting, DateTimeOffset now)
    {
        foreach (var (upgradeId, connection) in waiting)
        {
            if (connection.ExpiresAt <= now)
            {
                waiting.Remove(upgradeId);
            }
        }
    }
}
