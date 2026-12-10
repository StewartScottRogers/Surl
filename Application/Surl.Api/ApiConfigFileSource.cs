using Surl.Cli;

namespace Surl.Api;

/// <summary>
/// The <see cref="IConfigFileSource"/> <see cref="SurlServerOptions.ConfigFiles"/> are read through
/// (ADR-0101 decision 2): the same file reader the start's other files use, so a test gives a config
/// file in memory as it gives a <c>--user-file</c>; the disk when the host seam is null. Unlike
/// <c>surl</c>'s, it keeps why a file could not be read, for the start failure's text (BL-2531).
/// </summary>
/// <param name="readFile">Reads a file's bytes, or throws as <see cref="File.ReadAllBytes(string)"/> does; null reads the disk.</param>
internal sealed class ApiConfigFileSource(Func<string, byte[]>? readFile) : IConfigFileSource
{
    private string? failureReason;

    /// <inheritdoc/>
    public byte[]? Read(string path, int maxByteCount)
    {
        try
        {
            var content = (readFile ?? File.ReadAllBytes)(path);
            return content.Length <= maxByteCount ? content : content[..maxByteCount];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            failureReason = exception.Message;
            return null;
        }
    }

    /// <inheritdoc/>
    public string IdentityOf(string path) => Path.GetFullPath(path);

    /// <summary>
    /// Adds the reason a file could not be read to <paramref name="failure"/>'s message. The parser refuses at the
    /// first unreadable file, so when one failed, the refusal is its <c>(37) Could not read config file</c>.
    /// </summary>
    /// <param name="failure">The parser's refusal.</param>
    /// <returns>The refusal with the reason, or <paramref name="failure"/> when every file was read.</returns>
    internal CommandLineFailure WithReadFailureReason(CommandLineFailure failure) =>
        failureReason is null ? failure : failure with { Message = $"{failure.Message}: {failureReason}" };
}
