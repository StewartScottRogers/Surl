using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

/// <summary>A clock a test moves by hand.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan by) => now += by;
}

/// <summary>An <see cref="IIdentifierRandom"/> that repeats for one seed, standing in for <c>--random-seed</c>.</summary>
internal sealed class SeededIdentifierRandom(int seed) : IIdentifierRandom
{
    private readonly Random random = new(seed);

    public void NextBytes(Span<byte> destination) => random.NextBytes(destination);
}

/// <summary>A fault plan that makes every store write run out of space.</summary>
internal sealed class OutOfSpaceFaultPlan : IFaultPlan
{
    public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
        ValueTask.FromResult<FaultRule?>(point.Stage == FaultStage.StoreWrite ? new FaultRule("full", FaultKind.OutOfSpace) : null);
}

/// <summary>Builds the pieces the lock tests use.</summary>
internal static class LockTestKit
{
    public static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    public static readonly ContentCaller Alice = ContentCaller.ForAccount("alice", "http");

    public const string ExclusiveBody =
        "<?xml version=\"1.0\" encoding=\"utf-8\" ?><D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype>"
        + "<D:owner><D:href>http://example.org/~ejw/contact.html</D:href></D:owner></D:lockinfo>";

    public const string SharedBody =
        "<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:shared/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>";

    public static (WebDavState State, ManualTimeProvider Clock) NewState(int seed = 1)
    {
        var clock = new ManualTimeProvider(Start);
        return (new WebDavState(clock, new SeededIdentifierRandom(seed)), clock);
    }

    public static WebDavRequest Request(
        string path,
        string? body = null,
        string? depth = null,
        string? ifField = null,
        string? lockToken = null,
        string? timeout = null,
        ContentCaller? caller = null) =>
        new(path, depth, body is null ? [] : Encoding.UTF8.GetBytes(body), caller ?? Alice, ifField, lockToken, timeout);

    public static ContentStore Uploads(IFaultPlan? faults = null)
    {
        var options = new ContentExposureOptions { AllowUploads = true };
        if (faults is null)
        {
            return WebDavTestContent.Store(options);
        }

        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        return new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, options, [], [], null, faults);
    }

    /// <summary>The token of the one lock a <c>LOCK</c> answer made, read from its <c>Lock-Token</c> field.</summary>
    public static string TokenOf(WebDavAnswer answer) => WebDavTestContent.FieldOf(answer, "Lock-Token").Trim('<', '>');
}
