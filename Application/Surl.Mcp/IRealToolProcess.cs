namespace Surl.Mcp;

/// <summary>The real tool the front door starts, so tests can inject one that crashes, hangs or answers garbage.</summary>
internal interface IRealToolProcess : IDisposable
{
    /// <summary>Gets its standard input; disposing it ends the input.</summary>
    Stream Input { get; }

    /// <summary>Gets its standard output.</summary>
    Stream Output { get; }

    /// <summary>Gets its standard error.</summary>
    Stream Error { get; }

    /// <summary>Waits for it to end.</summary>
    /// <returns>Its exit code.</returns>
    Task<int> WaitForExitAsync();

    /// <summary>Ends it at once; does nothing when it has already ended.</summary>
    void Kill();
}
