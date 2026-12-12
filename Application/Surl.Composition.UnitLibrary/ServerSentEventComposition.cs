using Surl.Cli;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--sse</c> (ADR-0220 decision 11): reads each event file once at start and builds the one set of event streams the
/// HTTP/1.x, HTTP/2 and HTTP/3 servers share.
/// </summary>
internal static class ServerSentEventComposition
{
    /// <summary>Reads each <c>--sse</c> file and adds its finite stream.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="readStartFile">Reads a start file's bytes (the <c>ReadStartFile</c> seam); the disk is read when it is <see langword="null"/>.</param>
    /// <returns>The streams, or <see langword="null"/> when no <c>--sse</c> was given; or the exit code and text of the refusal.</returns>
    internal static (ServerSentEventStreams? Streams, SurlExitCode ExitCode, string? FailureMessage) Compose(
        SurlCommandLine commandLine, Func<string, byte[]>? readStartFile)
    {
        if (commandLine.EventStreams.Count == 0)
        {
            return (null, SurlExitCode.Ok, null);
        }

        var streams = new ServerSentEventStreams();
        foreach (var configured in commandLine.EventStreams)
        {
            byte[] content;
            try
            {
                content = readStartFile is null ? File.ReadAllBytes(configured.File) : readStartFile(configured.File);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                return (null, SurlExitCode.CouldNotReadFile, $"(37) Could not read event stream file {configured.File}");
            }

            try
            {
                streams.Add(configured.StreamPath, ServerSentEventFile.Parse(content), open: false);
            }
            catch (FormatException failure)
            {
                return (null, SurlExitCode.FailedInit, $"(2) option --sse: {configured.File}: {failure.Message}");
            }
        }

        return (streams, SurlExitCode.Ok, null);
    }
}
