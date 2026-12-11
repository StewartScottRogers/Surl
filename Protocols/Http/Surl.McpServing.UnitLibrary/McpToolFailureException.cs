namespace Surl.McpServing;

/// <summary>
/// Thrown by a tool's handler to report a failure inside the tool: the core answers it as a <c>tools/call</c>
/// result with <c>isError</c> true and a fixed text block, never as a JSON-RPC error
/// (ADR-0103 decision 1, amendment 9). The message goes to the host's failure report, never to the client; a handler that wants the client to read a text returns <see cref="McpToolResult.FromFailure(string)"/>. Any other exception is answered <c>-32603 Internal error</c> without its text.
/// </summary>
public sealed class McpToolFailureException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="McpToolFailureException" /> class.</summary>
    public McpToolFailureException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="McpToolFailureException" /> class.</summary>
    /// <param name="message">What went wrong, for the host's failure report; the client is not shown it.</param>
    public McpToolFailureException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="McpToolFailureException" /> class.</summary>
    /// <param name="message">What went wrong, for the host's failure report; the client is not shown it.</param>
    /// <param name="innerException">The exception that caused it.</param>
    public McpToolFailureException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
