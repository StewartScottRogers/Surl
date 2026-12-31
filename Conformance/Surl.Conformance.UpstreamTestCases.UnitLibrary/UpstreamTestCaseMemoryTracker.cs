using System.Globalization;
using System.Text.RegularExpressions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The state <see cref="UpstreamTestCaseMemoryAnalysis.Analyze"/> keeps while it reads a memory
/// dump line by line: the addresses, descriptors, files and address lists that are still open.
/// </summary>
internal sealed class UpstreamTestCaseMemoryTracker
{
    private const long Freed = -1;

    private static readonly Regex LimitLine = new("^LIMIT [^ ]*:[0-9]* ", RegexOptions.CultureInvariant);

    private static readonly Regex EntryLine = new("^(?<kind>MEM|FD|FILE|GETNAME|ADDR) (?<source>[^ ]*):(?<number>[0-9]*) (?<call>.*)", RegexOptions.CultureInvariant);

    private static readonly Regex FreeCall = new(@"free\((?:\(nil\)|0x(?<address>[0-9a-f]*))", RegexOptions.CultureInvariant);

    private static readonly Regex AllocateCall = new(@"(?:(?<function>malloc)\((?<size>[0-9]*)\)|(?<function>calloc)\((?<count>[0-9]*),(?<size>[0-9]*)\)"
        + @"|(?<function>realloc)\((?:\(nil\)|0x(?<old>[0-9a-f]*)), (?<size>[0-9]*)\)"
        + @"|(?<function>strdup|wcsdup)\(0x[0-9a-f]*\) \((?<size>[0-9]*)\)) = 0x(?<address>[0-9a-f]*)",
        RegexOptions.CultureInvariant);

    private static readonly Regex OpenDescriptorCall = new(@"(?:socket\(\)|accept\(\)) = (?<descriptor>[0-9]+)|socketpair\(\) = (?<descriptor>[0-9]+) (?<descriptor>[0-9]+)", RegexOptions.CultureInvariant);

    private static readonly Regex CloseDescriptorCall = new(@"sclose\((?<descriptor>[0-9]*)\)", RegexOptions.CultureInvariant);

    private static readonly Regex OpenStreamCall = new("f[d]*open\\(\"(?:.*)\",\"(?:[^\"]*)\"\\) = (?:\\(nil\\)|0x(?<address>[0-9a-f]*))", RegexOptions.CultureInvariant);

    private static readonly Regex CloseStreamCall = new(@"fclose\(0x(?<address>[0-9a-f]*)\)", RegexOptions.CultureInvariant);

    private static readonly Regex ResolveCall = new(@"getaddrinfo\(\) = (?:\(nil\)|(?<address>0x[0-9a-f]*))", RegexOptions.CultureInvariant);

    private static readonly Regex FreeAddressListCall = new(@"freeaddrinfo\((?<address>0x[0-9a-f]*)\)", RegexOptions.CultureInvariant);

    private readonly List<string> problems = [];

    // Address to the bytes allocated there, or Freed; 0 once realloc moved it away.
    private readonly Dictionary<string, long> sizes = new(StringComparer.Ordinal);

    // Address to the source line that allocated or freed it.
    private readonly Dictionary<string, string> places = new(StringComparer.Ordinal);

    // What is open, each to the source line that opened it.
    private readonly Dictionary<string, string> descriptors = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> streams = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> addressLists = new(StringComparer.Ordinal);

    private long total;

    private long maximum;

    private long allocations;

    /// <summary>
    /// Takes one line of the dump into account.
    /// </summary>
    /// <param name="line">The line, without its LF.</param>
    public void Read(string line)
    {
        if (line.StartsWith("BT", StringComparison.Ordinal) || LimitLine.IsMatch(line))
        {
            return;
        }

        var match = EntryLine.Match(line);
        if (!match.Success)
        {
            problems.Add($"Not recognized prefix line: {line}");
            return;
        }

        var place = $"{match.Groups["source"].Value}:{match.Groups["number"].Value}";
        ReadEntry(match.Groups["kind"].Value, match.Groups["call"].Value, place, line);
    }

    /// <summary>
    /// Adds what was never released to the problems.
    /// </summary>
    /// <returns>The analysis of the lines read.</returns>
    public UpstreamTestCaseMemoryAnalysis Finish()
    {
        if (total != 0)
        {
            problems.Add($"Leak detected: memory still allocated: {total} bytes");
            problems.AddRange(sizes.Where(entry => entry.Value > 0)
                .Select(entry => $"At 0x{entry.Key}, there is {entry.Value} bytes allocated by {places[entry.Key]}"));
        }

        problems.AddRange(descriptors.Values.Select(place => $"Open file descriptor created at {place}"));
        problems.AddRange(streams.Values.Select(place => $"fopen() left open, called at {place}"));
        problems.AddRange(addressLists.Values.Select(place => $"getaddrinfo() result left, called at {place}"));

        return new UpstreamTestCaseMemoryAnalysis(problems, allocations, maximum);
    }

    private void ReadEntry(string kind, string call, string place, string line)
    {
        switch (kind)
        {
            case "MEM":
                ReadMemory(call, place, line);
                break;
            case "FD":
                ReadDescriptor(call, place, line);
                break;
            case "FILE":
                ReadStream(call, place, line);
                break;
            case "ADDR":
                ReadAddressList(call, place, line);
                break;
        }
    }

    private void ReadMemory(string call, string place, string line)
    {
        var free = FreeCall.Match(call);
        var allocate = AllocateCall.Match(call);
        if (free.Success)
        {
            Release(free.Groups["address"], place, line);
        }
        else if (allocate.Success)
        {
            Allocate(allocate, place, line);
        }
        else
        {
            problems.Add($"Not recognized input line: {call}");
        }
    }

    // free(NULL) has no address and does nothing.
    private void Release(Group address, string place, string line)
    {
        if (!address.Success)
        {
            return;
        }

        if (!sizes.TryGetValue(address.Value, out var size))
        {
            problems.Add($"FREE ERROR: No memory allocated: {line}");
        }
        else if (size == Freed)
        {
            problems.Add($"FREE ERROR: Memory freed twice at {places[address.Value]}: {line}");
        }
        else
        {
            total -= size;
            sizes[address.Value] = Freed;
            places[address.Value] = place;
        }
    }

    // One of malloc, calloc, realloc, strdup and wcsdup: the size is one factor, or two for calloc.
    private void Allocate(Match call, string place, string line)
    {
        var address = call.Groups["address"].Value;
        var size = Number(call.Groups["size"].Value) * (call.Groups["count"].Success ? Number(call.Groups["count"].Value) : 1);
        var function = call.Groups["function"].Value;

        if (function is "malloc" or "calloc" && sizes.GetValueOrDefault(address) > 0)
        {
            problems.Add($"Mixed debug compile: 0x{address} is already allocated: {line}");
        }

        MoveFrom(call.Groups["old"]);
        sizes[address] = size;
        places[address] = place;
        total += size;
        maximum = Math.Max(maximum, total);
        allocations++;
    }

    // realloc gives up its old block, when it had one.
    private void MoveFrom(Group old)
    {
        if (old.Success)
        {
            total -= sizes.GetValueOrDefault(old.Value);
            sizes[old.Value] = 0;
        }
    }

    private void ReadDescriptor(string call, string place, string line)
    {
        var open = OpenDescriptorCall.Match(call);
        var close = CloseDescriptorCall.Match(call);
        if (open.Success)
        {
            foreach (Capture descriptor in open.Groups["descriptor"].Captures)
            {
                descriptors[descriptor.Value] = place;
            }
        }
        else if (close.Success && !descriptors.Remove(close.Groups["descriptor"].Value))
        {
            problems.Add($"Close without open: {line}");
        }
    }

    private void ReadStream(string call, string place, string line)
    {
        var open = OpenStreamCall.Match(call);
        var close = CloseStreamCall.Match(call);
        if (open.Success)
        {
            Remember(streams, open.Groups["address"], place);
        }
        else if (close.Success && !streams.Remove(close.Groups["address"].Value))
        {
            problems.Add($"fclose() without fopen(): {line}");
        }
    }

    private void ReadAddressList(string call, string place, string line)
    {
        var resolve = ResolveCall.Match(call);
        var free = FreeAddressListCall.Match(call);
        if (resolve.Success)
        {
            Remember(addressLists, resolve.Groups["address"], place);
        }
        else if (free.Success && !addressLists.Remove(free.Groups["address"].Value))
        {
            problems.Add($"freeaddrinfo() without getaddrinfo(): {line}");
        }
    }

    // A call that returned NULL has no address and opened nothing.
    private static void Remember(Dictionary<string, string> open, Group address, string place)
    {
        if (address.Success)
        {
            open[address.Value] = place;
        }
    }

    private static long Number(string digits) =>
        long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
