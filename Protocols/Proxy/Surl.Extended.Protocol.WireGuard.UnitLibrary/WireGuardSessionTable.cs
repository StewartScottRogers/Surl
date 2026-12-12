namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The sessions of answered handshakes, found by the index the peer gave. It is bounded: past <c>capacity</c> sessions the
/// oldest is forgotten, so a client that handshakes without end cannot grow it.
/// </summary>
internal sealed class WireGuardSessionTable(int capacity)
{
    private readonly Dictionary<uint, WireGuardSession> sessions = [];
    private readonly Queue<uint> oldestFirst = new();
    private readonly Lock gate = new();

    /// <summary>The number of sessions held.</summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                return sessions.Count;
            }
        }
    }

    /// <summary>Finds a session by the index the peer gave it.</summary>
    public WireGuardSession? Find(uint localIndex)
    {
        lock (gate)
        {
            return sessions.GetValueOrDefault(localIndex);
        }
    }

    /// <summary>
    /// Draws an index no held session has (taking the next free number when the draw is taken), builds the session
    /// with it and holds it, forgetting the oldest session when the table is full.
    /// </summary>
    public WireGuardSession Add(IWireGuardRandom random, Func<uint, WireGuardSession> build)
    {
        Span<byte> drawn = stackalloc byte[sizeof(uint)];
        random.Fill(WireGuardRandomLabel.Index, drawn);
        uint index = BitConverter.ToUInt32(drawn);
        lock (gate)
        {
            while (sessions.ContainsKey(index))
            {
                index++;
            }

            if (sessions.Count >= capacity)
            {
                sessions.Remove(oldestFirst.Dequeue());
            }

            WireGuardSession session = build(index);
            sessions[index] = session;
            oldestFirst.Enqueue(index);

            return session;
        }
    }
}
