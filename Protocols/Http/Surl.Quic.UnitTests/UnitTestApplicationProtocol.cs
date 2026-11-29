namespace Surl.Quic;

/// <summary>An application protocol that runs the test's script and records the connection it was handed.</summary>
internal sealed class UnitTestApplicationProtocol(Func<QuicApplicationConnection, CancellationToken, Task> script) : IQuicApplicationProtocol
{
    private int calls;

    /// <summary>How many calls <see cref="ServeAsync"/> has recorded; a test that sees a call counted also sees its <see cref="Connection"/>.</summary>
    public int Calls => Volatile.Read(ref calls);

    /// <summary>The connection of the latest call, or null before the first.</summary>
    public QuicApplicationConnection? Connection { get; private set; }

    public Task ServeAsync(QuicApplicationConnection connection, CancellationToken cancellationToken)
    {
        // The connection is stored before the call is counted: a test waits for Calls on another
        // thread and reads Connection as soon as it sees the count.
        Connection = connection;
        Interlocked.Increment(ref calls);
        return script(connection, cancellationToken);
    }
}
