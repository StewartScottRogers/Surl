namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A clock stopped at one instant that runs <see cref="OnNextRead"/> the next time it is read, so a
/// test can act at the point where the code under test asks for the time.
/// </summary>
internal sealed class UnitTestCallbackTimeProvider : TimeProvider
{
    /// <summary>Run once, by the next read of the clock.</summary>
    public Action? OnNextRead { get; set; }

    public override DateTimeOffset GetUtcNow()
    {
        var callback = OnNextRead;
        OnNextRead = null;
        callback?.Invoke();
        return new(2026, 9, 29, 8, 0, 0, TimeSpan.Zero);
    }
}
