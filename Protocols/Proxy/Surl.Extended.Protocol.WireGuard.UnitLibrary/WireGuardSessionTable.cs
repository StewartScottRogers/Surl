namespace Surl.Extended.Protocol.WireGuard;

/// <summary>What confirming a session changed: the confirmed session it replaced as the client's newest, and the older ones it dropped.</summary>
/// <param name="Replaced">The client's newest confirmed session until now, which stays as the previous one; <see langword="null"/> for a first key.</param>
/// <param name="Dropped">The sessions of that client older than the previous one, which are forgotten.</param>
internal sealed record WireGuardConfirmation(WireGuardSession? Replaced, IReadOnlyList<WireGuardSession> Dropped);

/// <summary>
/// The sessions of answered handshakes, found by the index the peer gave. It is bounded: past <c>capacity</c> sessions the
/// oldest is forgotten, so a client that handshakes without end cannot grow it. A client has at most the three sessions of whitepaper
/// section 6.1 that matter: the next (answered, not yet confirmed), the current (its newest confirmed) and the previous one; confirming a
/// session forgets the client's sessions older than the previous one.
/// </summary>
internal sealed class WireGuardSessionTable(int capacity)
{
    private readonly Dictionary<uint, LinkedListNode<WireGuardSession>> byIndex = [];
    private readonly LinkedList<WireGuardSession> oldestFirst = new();
    private readonly Lock gate = new();
    private long sequence;

    /// <summary>The number of sessions held.</summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                return byIndex.Count;
            }
        }
    }

    /// <summary>Finds a session by the index the peer gave it.</summary>
    public WireGuardSession? Find(uint localIndex)
    {
        lock (gate)
        {
            return byIndex.TryGetValue(localIndex, out LinkedListNode<WireGuardSession>? node) ? node.Value : null;
        }
    }

    /// <summary>The client's newest confirmed session, or <see langword="null"/> when it has none.</summary>
    public WireGuardSession? FindCurrent(string peerKey)
    {
        lock (gate)
        {
            return NewestConfirmedOf(peerKey, null);
        }
    }

    /// <summary>
    /// Draws an index no held session has (taking the next free number when the draw is taken), builds the session
    /// with it and holds it, forgetting the oldest session when the table is full.
    /// </summary>
    /// <returns>The new session and the session forgotten to make room, if any.</returns>
    public (WireGuardSession Session, WireGuardSession? Evicted) Add(IWireGuardRandom random, Func<uint, WireGuardSession> build)
    {
        Span<byte> drawn = stackalloc byte[sizeof(uint)];
        random.Fill(WireGuardRandomLabel.Index, drawn);
        uint index = BitConverter.ToUInt32(drawn);
        lock (gate)
        {
            while (byIndex.ContainsKey(index))
            {
                index++;
            }

            WireGuardSession? evicted = byIndex.Count >= capacity ? RemoveNode(oldestFirst.First!) : null;
            WireGuardSession session = build(index);
            session.Sequence = ++sequence;
            byIndex[index] = oldestFirst.AddLast(session);

            return (session, evicted);
        }
    }

    /// <summary>Forgets every session and returns them, oldest first.</summary>
    public IReadOnlyList<WireGuardSession> RemoveAll()
    {
        lock (gate)
        {
            List<WireGuardSession> all = [.. oldestFirst];
            all.ForEach(session => session.End());
            oldestFirst.Clear();
            byIndex.Clear();

            return all;
        }
    }

    /// <summary>Forgets the sessions made at least <paramref name="lifetime"/> before <paramref name="now"/> and returns them.</summary>
    public IReadOnlyList<WireGuardSession> RemoveExpired(DateTimeOffset now, TimeSpan lifetime)
    {
        List<WireGuardSession> expired = [];
        lock (gate)
        {
            while (oldestFirst.First is { } oldest && now - oldest.Value.CreatedAt >= lifetime)
            {
                expired.Add(RemoveNode(oldest));
            }
        }

        return expired;
    }

    /// <summary>
    /// Marks <paramref name="session"/> confirmed and forgets the client's sessions older than its previous one.
    /// Returns <see langword="null"/> when it was already confirmed.
    /// </summary>
    public WireGuardConfirmation? Confirm(WireGuardSession session)
    {
        lock (gate)
        {
            if (session.IsConfirmed)
            {
                return null;
            }

            WireGuardSession? replaced = NewestConfirmedOf(session.PeerKey, session);
            session.IsConfirmed = true;
            long keepFrom = replaced?.Sequence ?? session.Sequence;
            List<WireGuardSession> dropped = [.. oldestFirst.Where(held => held.PeerKey == session.PeerKey && held.Sequence < keepFrom)];
            foreach (WireGuardSession gone in dropped)
            {
                RemoveNode(byIndex[gone.LocalIndex]);
            }

            return new WireGuardConfirmation(replaced, dropped);
        }
    }

    private WireGuardSession? NewestConfirmedOf(string peerKey, WireGuardSession? except)
    {
        for (LinkedListNode<WireGuardSession>? node = oldestFirst.Last; node is not null; node = node.Previous)
        {
            if (node.Value.IsConfirmed && node.Value.PeerKey == peerKey && node.Value != except)
            {
                return node.Value;
            }
        }

        return null;
    }

    private WireGuardSession RemoveNode(LinkedListNode<WireGuardSession> node)
    {
        oldestFirst.Remove(node);
        byIndex.Remove(node.Value.LocalIndex);
        node.Value.End();

        return node.Value;
    }
}
