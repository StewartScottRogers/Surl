namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Remembers the port numbers the cases running side by side hold, so no two cases hold the same number
/// on any host. The operating system numbers each listener on its own, so one case's IPv4 listener can
/// draw the number another case's <c>::1</c> listener holds, and a client that tries <c>localhost</c> (<c>::1</c>
/// first) then reaches the other case's server half (BL-2912, test798 landing in test673's recording).
/// </summary>
internal class UpstreamTestCasePortRegistry
{
    private readonly object gate = new();
    private readonly HashSet<int> held = [];

    /// <summary>
    /// Holds every nonzero number in <paramref name="ports"/> for one case, all or none.
    /// </summary>
    /// <param name="ports">The bound ports of one case's listeners; zero (not bound to a port) is ignored.</param>
    /// <returns><see langword="false"/>, holding nothing, when another case already holds any of them.</returns>
    public virtual bool TryHold(IEnumerable<int> ports)
    {
        ArgumentNullException.ThrowIfNull(ports);

        var wanted = ports.Where(port => port != 0).ToHashSet();
        lock (gate)
        {
            if (wanted.Overlaps(held))
            {
                return false;
            }

            held.UnionWith(wanted);
            return true;
        }
    }

    /// <summary>Lets go of numbers a case held, so a later case may draw them.</summary>
    /// <param name="ports">The same ports the case held.</param>
    public void Release(IEnumerable<int> ports)
    {
        ArgumentNullException.ThrowIfNull(ports);

        lock (gate)
        {
            held.ExceptWith(ports);
        }
    }
}
