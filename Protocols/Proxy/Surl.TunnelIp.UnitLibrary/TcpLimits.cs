namespace Surl.TunnelIp;

/// <summary>The bounds the TCP side of a <see cref="TunnelEndpoint"/> keeps (ADR-0219 decision 4: every buffer and table is bounded).</summary>
/// <param name="MaxConnections">The most connections the endpoint tracks at once, half-open and TIME-WAIT included; a SYN beyond it is dropped.</param>
/// <param name="MaxPendingAccepts">The most established connections that wait for <see cref="TunnelTcpListener.AcceptAsync"/> on one listener; one beyond it is reset.</param>
/// <param name="BufferBytes">The size of each connection's receive buffer and of its send buffer, 1 to 65,535 (there is no window scaling).</param>
/// <param name="TimeWait">How long a connection that closed both ways is kept so a late segment is not taken for a new connection (ADR-0219 decision 4: 2 minutes).</param>
public sealed record TcpLimits(
    int MaxConnections = 1024,
    int MaxPendingAccepts = 128,
    int BufferBytes = ushort.MaxValue,
    TimeSpan? TimeWait = null)
{
    /// <summary>The limits an endpoint uses when none are given.</summary>
    public static TcpLimits Default { get; } = new();

    /// <summary>The TIME-WAIT length in force: <see cref="TimeWait"/>, or 2 minutes when it is null.</summary>
    public TimeSpan EffectiveTimeWait => TimeWait ?? TimeSpan.FromMinutes(2);

    /// <summary>Throws when a limit is outside what the stack can honour.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A limit is below 1, <see cref="BufferBytes"/> is above 65,535, or the TIME-WAIT length is negative.</exception>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxConnections, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxPendingAccepts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(BufferBytes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(BufferBytes, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(EffectiveTimeWait, TimeSpan.Zero);
    }
}
