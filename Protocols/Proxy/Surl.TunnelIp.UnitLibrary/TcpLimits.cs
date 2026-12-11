namespace Surl.TunnelIp;

/// <summary>The bounds the TCP side of a <see cref="TunnelEndpoint"/> keeps (ADR-0219 decision 4: every buffer and table is bounded).</summary>
/// <param name="MaxConnections">The most connections the endpoint tracks at once, half-open and TIME-WAIT included; a SYN beyond it is dropped.</param>
/// <param name="MaxPendingAccepts">The most established connections that wait for <see cref="TunnelTcpListener.AcceptAsync"/> on one listener; one beyond it is reset.</param>
/// <param name="BufferBytes">The size of each connection's receive buffer and of its send buffer, 1 to 65,535 (there is no window scaling); bytes held out of order count against the receive buffer's window.</param>
/// <param name="TimeWait">How long a connection that closed both ways is kept so a late segment is not taken for a new connection (ADR-0219 decision 4: 2 minutes).</param>
/// <param name="MaxRetransmissions">How many times unacknowledged bytes are retransmitted before the connection is reset (ADR-0219 decision 4: 15).</param>
/// <param name="FinWait2Timeout">How long a connection whose FIN was acknowledged waits for the peer's FIN before it is reset; ADR-0219 and RFC 9293 name no value, so the default is 60 seconds, as Linux's <c>tcp_fin_timeout</c>.</param>
public sealed record TcpLimits(
    int MaxConnections = 1024,
    int MaxPendingAccepts = 128,
    int BufferBytes = ushort.MaxValue,
    TimeSpan? TimeWait = null,
    int MaxRetransmissions = 15,
    TimeSpan? FinWait2Timeout = null)
{
    /// <summary>The limits an endpoint uses when none are given.</summary>
    public static TcpLimits Default { get; } = new();

    /// <summary>The TIME-WAIT length in force: <see cref="TimeWait"/>, or 2 minutes when it is null.</summary>
    public TimeSpan EffectiveTimeWait => TimeWait ?? TimeSpan.FromMinutes(2);

    /// <summary>The FIN-WAIT-2 wait in force: <see cref="FinWait2Timeout"/>, or 60 seconds when it is null.</summary>
    public TimeSpan EffectiveFinWait2Timeout => FinWait2Timeout ?? TimeSpan.FromSeconds(60);

    /// <summary>Throws when a limit is outside what the stack can honour.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A count limit is below 1, <see cref="BufferBytes"/> is above 65,535, or a wait is negative.</exception>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxConnections, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxPendingAccepts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(BufferBytes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(BufferBytes, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(EffectiveTimeWait, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxRetransmissions, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(EffectiveFinWait2Timeout, TimeSpan.Zero);
    }
}
