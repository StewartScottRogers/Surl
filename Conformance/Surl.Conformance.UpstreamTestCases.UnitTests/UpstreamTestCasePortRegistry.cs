namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Hands the cases running side by side the port numbers their server halves bind, each number to one
/// case at a time. The numbers are chosen before anything binds them, and lie below the range every
/// platform draws a port from on its own (Linux 32768 upwards, Windows and macOS 49152 upwards), so no
/// listener is ever bound, even briefly, on a number another case holds on another host: a client that
/// tries <c>localhost</c> (<c>::1</c> first) would reach it (BL-2912; BL-2984, where a listener bound on a
/// drawn number and then given up reset the connections it had taken).
/// </summary>
/// <param name="startOffset">Where in the range the first number is taken from.</param>
internal class UpstreamTestCasePortRegistry(int startOffset)
{
    /// <summary>The lowest number handed out.</summary>
    public const int FirstPort = 20000;

    /// <summary>How many numbers there are, upwards from <see cref="FirstPort"/>.</summary>
    public const int PortCount = 10000;

    private readonly object gate = new();
    private readonly HashSet<int> held = [];
    private int next = startOffset;

    /// <summary>Starts at a random place in the range, so two runs on one machine seldom meet.</summary>
    public UpstreamTestCasePortRegistry()
        : this(Random.Shared.Next(PortCount))
    {
    }

    /// <summary>
    /// Holds <paramref name="count"/> numbers no case holds, going round the range so a released number
    /// is not used again soon.
    /// </summary>
    /// <param name="count">How many numbers.</param>
    /// <returns>The numbers, all different.</returns>
    /// <exception cref="InvalidOperationException">Fewer than <paramref name="count"/> numbers are free.</exception>
    public virtual int[] Reserve(int count)
    {
        lock (gate)
        {
            if (count > PortCount - held.Count)
            {
                throw new InvalidOperationException($"Fewer than {count} of the {PortCount} test ports are free.");
            }

            var reserved = new int[count];
            for (var index = 0; index < count; next = (next + 1) % PortCount)
            {
                if (held.Add(FirstPort + next))
                {
                    reserved[index++] = FirstPort + next;
                }
            }

            return reserved;
        }
    }

    /// <summary>Lets go of numbers a case held, so a later case may be given them.</summary>
    /// <param name="ports">The numbers <see cref="Reserve"/> gave.</param>
    public void Release(IEnumerable<int> ports)
    {
        ArgumentNullException.ThrowIfNull(ports);

        lock (gate)
        {
            held.ExceptWith(ports);
        }
    }
}
