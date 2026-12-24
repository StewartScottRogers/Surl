using System.Text;
using System.Xml.Linq;
using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

/// <summary>
/// What WebDAV remembers that the content store does not: the dead properties of each resource and its write locks (<see cref="Locks"/>) (ADR-0213 decisions 6 and 7). One instance per server instance; nothing is static. Safe for concurrent use.
/// </summary>
/// <remarks>
/// A resource is keyed by its absolute path with each segment percent-encoded and no trailing slash (<c>/</c> for the
/// root), the form <c>D:href</c> has for a file. Limits: <see cref="MaxPropertiesPerResource"/> properties on a resource,
/// <see cref="MaxValueBytes"/> bytes in one property's XML, <see cref="MaxPropertiesInAll"/> properties in all.
/// </remarks>
public sealed class WebDavState
{
    /// <summary>The most dead properties one resource holds.</summary>
    public const int MaxPropertiesPerResource = 64;

    /// <summary>The most bytes one dead property's XML (UTF-8) may take.</summary>
    public const int MaxValueBytes = 8192;

    /// <summary>The most dead properties the state holds.</summary>
    public const int MaxPropertiesInAll = 10_000;

    private readonly Lock gate = new();
    private readonly Dictionary<string, List<XElement>> deadProperties = new(StringComparer.Ordinal);
    private int total;

    /// <summary>
    /// Makes an empty state.
    /// </summary>
    /// <param name="timeProvider">The clock lock timeouts run on; the system clock when <see langword="null"/>.</param>
    /// <param name="random">Where lock tokens come from (<c>--random-seed</c> makes them repeat); the operating system's
    /// when <see langword="null"/>.</param>
    public WebDavState(TimeProvider? timeProvider = null, IIdentifierRandom? random = null)
    {
        Locks = new WebDavLockTable(timeProvider ?? TimeProvider.System, random ?? new SystemIdentifierRandom());
        Locks.Changed += change => Changed?.Invoke(change);
    }

    /// <summary>
    /// Raised after a dead property or a lock is set, moved, copied, removed or expires (ADR-0213 decision 6), naming the
    /// resource only: never a lock token and never a property value. <see cref="Reset"/> and <see cref="Restore"/> raise
    /// nothing for the properties. It is raised while the state's lock is held, so a handler must neither block nor wait for
    /// another thread.
    /// </summary>
    public event Action<WebDavStateChange>? Changed;

    /// <summary>
    /// The key of a resource, given its path decoded: each segment percent-encoded and no trailing slash, <c>/</c> for the root.
    /// </summary>
    /// <param name="decodedPath">The path as a person writes it, such as <c>/a b.txt</c>.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="decodedPath"/> is null.</exception>
    public static string KeyOfPath(string decodedPath)
    {
        ArgumentNullException.ThrowIfNull(decodedPath);
        return WebDavHref.KeyOf(WebDavHref.Of(decodedPath, isCollection: false));
    }

    /// <summary>The write locks (ADR-0213 decision 7); reset, snapshotted, restored and dropped with the rest of the state.</summary>
    public WebDavLockTable Locks { get; }

    /// <summary>
    /// The dead properties of a resource, in the order they were set; new elements each call.
    /// </summary>
    /// <param name="path">The resource key.</param>
    /// <returns>The properties; empty when it has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public IReadOnlyList<XElement> PropertiesOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (gate)
        {
            return deadProperties.TryGetValue(path, out List<XElement>? held) ? [.. held.Select(property => new XElement(property))] : [];
        }
    }

    /// <summary>
    /// Applies the instructions in order, all or nothing (RFC 4918, section 9.2.1). A <c>set</c> of a name the resource has
    /// replaces it in place; a <c>remove</c> of a name it lacks succeeds.
    /// </summary>
    /// <param name="path">The resource key.</param>
    /// <param name="instructions">The instructions.</param>
    /// <param name="seeded">Whether a store operation that seeds applies them, so the change is <see cref="WebDavChangeKind.Seeded"/>
    /// and not <see cref="WebDavChangeKind.Written"/>.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>-1 when all were applied; otherwise the index of the first <c>set</c> that a limit refuses, and nothing
    /// was changed.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public int Apply(string path, IReadOnlyList<DeadPropertyInstruction> instructions, bool seeded = false, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(instructions);
        lock (gate)
        {
            List<XElement> working = deadProperties.TryGetValue(path, out List<XElement>? held) ? [.. held] : [];
            int running = total;
            for (int index = 0; index < instructions.Count; index++)
            {
                if (!TryApplyOne(working, instructions[index], ref running))
                {
                    return index;
                }
            }

            Commit(path, working, running);
            Changed?.Invoke(new WebDavStateChange(seeded ? WebDavChangeKind.Seeded : WebDavChangeKind.Written, path, exchangeId));
            return -1;
        }
    }

    /// <summary>
    /// Drops the dead properties of a resource and of everything under it.
    /// </summary>
    /// <param name="path">The resource key.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void DropTree(string path, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        string below = path.TrimEnd('/') + "/";
        Locks.DropTree(path, exchangeId);
        lock (gate)
        {
            foreach (string key in deadProperties.Keys.Where(key => key == path || key.StartsWith(below, StringComparison.Ordinal)).ToList())
            {
                total -= deadProperties[key].Count;
                deadProperties.Remove(key);
                Changed?.Invoke(new WebDavStateChange(WebDavChangeKind.Deleted, key, exchangeId));
            }
        }
    }

    /// <summary>
    /// Gives a resource the dead properties another one has, as a <c>COPY</c> does (RFC 4918, section 9.8.2). The
    /// resource's own properties are replaced.
    /// </summary>
    /// <param name="from">The key of the resource copied.</param>
    /// <param name="to">The key of the copy.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns><see langword="false"/> when the copy would pass <see cref="MaxPropertiesInAll"/>; nothing was copied.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public bool CopyProperties(string from, string to, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        lock (gate)
        {
            if (!deadProperties.TryGetValue(from, out List<XElement>? held))
            {
                return true;
            }

            int replaced = deadProperties.TryGetValue(to, out List<XElement>? old) ? old.Count : 0;
            if (total - replaced + held.Count > MaxPropertiesInAll)
            {
                return false;
            }

            deadProperties[to] = [.. held.Select(property => new XElement(property))];
            total += held.Count - replaced;
            Changed?.Invoke(new WebDavStateChange(WebDavChangeKind.Written, to, exchangeId));
            return true;
        }
    }

    /// <summary>
    /// Moves the dead properties of a resource and of everything under it to the same places under another path, as a
    /// <c>MOVE</c> does (RFC 4918, section 9.9.1). The locks stay where they are.
    /// </summary>
    /// <param name="from">The key of the resource moved.</param>
    /// <param name="to">The key it now has.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public void MoveProperties(string from, string to, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        string below = from.TrimEnd('/') + "/";
        lock (gate)
        {
            foreach (string key in deadProperties.Keys.Where(key => key == from || key.StartsWith(below, StringComparison.Ordinal)).ToList())
            {
                List<XElement> moved = deadProperties[key];
                deadProperties.Remove(key);
                string movedTo = to.TrimEnd('/') + key[from.TrimEnd('/').Length..];
                deadProperties[movedTo] = moved;
                Changed?.Invoke(new WebDavStateChange(WebDavChangeKind.Deleted, key, exchangeId));
                Changed?.Invoke(new WebDavStateChange(WebDavChangeKind.Written, movedTo, exchangeId));
            }
        }
    }

    /// <summary>
    /// Forgets every dead property.
    /// </summary>
    public void Reset()
    {
        Locks.Reset();
        lock (gate)
        {
            deadProperties.Clear();
            total = 0;
        }
    }

    /// <summary>
    /// Takes a copy of every dead property.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public WebDavStateSnapshot Snapshot()
    {
        lock (gate)
        {
            return new WebDavStateSnapshot(
            [
                .. deadProperties.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .SelectMany(pair => pair.Value.Select(property => new DeadPropertyEntry(pair.Key, property.ToString(SaveOptions.DisableFormatting)))),
            ],
            Locks.Snapshot());
        }
    }

    /// <summary>
    /// Replaces every dead property with what a snapshot holds.
    /// </summary>
    /// <param name="snapshot">A snapshot <see cref="Snapshot"/> took.</param>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    public void Restore(WebDavStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Locks.Restore(snapshot.Locks);
        lock (gate)
        {
            deadProperties.Clear();
            foreach (DeadPropertyEntry entry in snapshot.DeadProperties)
            {
                if (!deadProperties.TryGetValue(entry.Path, out List<XElement>? held))
                {
                    held = [];
                    deadProperties[entry.Path] = held;
                }

                held.Add(XElement.Parse(entry.Element, LoadOptions.PreserveWhitespace));
            }

            total = snapshot.DeadProperties.Count;
        }
    }

    private static bool TryApplyOne(List<XElement> working, DeadPropertyInstruction instruction, ref int running)
    {
        int at = working.FindIndex(property => property.Name == instruction.Property.Name);
        if (!instruction.IsSet)
        {
            if (at >= 0)
            {
                working.RemoveAt(at);
                running--;
            }

            return true;
        }

        if (Encoding.UTF8.GetByteCount(instruction.Property.ToString(SaveOptions.DisableFormatting)) > MaxValueBytes)
        {
            return false;
        }

        var copy = new XElement(instruction.Property);
        if (at >= 0)
        {
            working[at] = copy;
            return true;
        }

        if (working.Count >= MaxPropertiesPerResource || running >= MaxPropertiesInAll)
        {
            return false;
        }

        working.Add(copy);
        running++;
        return true;
    }

    private void Commit(string path, List<XElement> working, int newTotal)
    {
        if (working.Count == 0)
        {
            deadProperties.Remove(path);
        }
        else
        {
            deadProperties[path] = working;
        }

        total = newTotal;
    }
}
