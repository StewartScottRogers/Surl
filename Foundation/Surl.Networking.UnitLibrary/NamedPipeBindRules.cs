using System.IO.Pipes;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The decisions behind a named pipe listener (ADR-0217, decisions 2, 4 and 5), kept apart from the
/// pipe so the fast tests cover every platform's arm: what is refused before a pipe is made, the name
/// <c>*</c> turns into, and how a failed first-instance creation is named.
/// </summary>
public static class NamedPipeBindRules
{
    /// <summary>
    /// The prefix of every name <c>surl</c> chooses for the address <c>*</c>.
    /// </summary>
    public const string ChosenNamePrefix = "surl-";

    /// <summary>
    /// Finds why a named pipe cannot be bound on this platform (ADR-0217, decision 4): every platform
    /// but Windows, where .NET's pipe is a Unix socket file with none of <c>CreateNamedPipe</c>'s security.
    /// </summary>
    /// <param name="isWindows">Whether the platform is Windows.</param>
    /// <returns><see cref="ListenerBindFailure.NamedPipeUnsupported"/> off Windows, otherwise <see langword="null"/>.</returns>
    public static ListenerBindFailure? FindRefusalBeforeBinding(bool isWindows) =>
        isWindows ? null : ListenerBindFailure.NamedPipeUnsupported;

    /// <summary>
    /// Chooses a pipe name for <see cref="NamedPipeAddress.ChosenName"/>: <c>surl-</c> and 32
    /// hexadecimal digits drawn from <paramref name="random"/>, so a seeded source gives the same
    /// name every run (ADR-0217, decision 2).
    /// </summary>
    /// <param name="random">The instance's random source.</param>
    /// <returns>The chosen pipe name, without the <c>\\.\pipe\</c> prefix.</returns>
    public static string ChooseName(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        var digits = new byte[16];
        random.NextBytes(digits);

        return ChosenNamePrefix + Convert.ToHexStringLower(digits);
    }

    /// <summary>
    /// Names why creating the first instance of a pipe failed (ADR-0217, decision 5). Windows refuses
    /// <c>FILE_FLAG_FIRST_PIPE_INSTANCE</c> on a pipe that exists with an access-denied or an I/O
    /// error, and either one means the name is taken.
    /// </summary>
    /// <param name="exception">What <see cref="NamedPipeServerStream"/>'s constructor threw.</param>
    /// <returns>The failure the bind is refused with.</returns>
    public static ListenerBindFailure ClassifyFirstInstanceFailure(Exception exception) => exception switch
    {
        UnauthorizedAccessException or IOException => ListenerBindFailure.AddressInUse,
        ArgumentException => ListenerBindFailure.NamedPipeNameInvalid,
        _ => ListenerBindFailure.Other,
    };
}
