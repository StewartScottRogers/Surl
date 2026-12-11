using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Networking;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// What <see cref="SurlServer"/> hands the composition from the host's side: how listeners start,
/// how the data directory is probed and locked, and where <c>SURL_EXTENSIONS</c> is read.
/// <see cref="Production"/> is what <see cref="SurlServer.StartAsync(SurlServerOptions, CancellationToken)"/>
/// uses; a test passes fakes so no socket or file is opened.
/// </summary>
/// <param name="CreateListenerFactory">Creates the factory that starts the listeners, given the server's TLS settings and the instance's clock.</param>
/// <param name="CanOpenDataDirectory">Tells whether the data directory can be opened.</param>
/// <param name="TakeDataDirectoryLock">Takes the data directory's <c>.surl/lock</c>.</param>
/// <param name="EnvironmentVariables">Reads <c>SURL_EXTENSIONS</c> when the options leave it to the process.</param>
internal sealed record SurlServerHostSeams(
    Func<ServerTlsSettings?, TimeProvider, IListenerFactory> CreateListenerFactory,
    Func<string, bool> CanOpenDataDirectory,
    Func<string, DataDirectoryLockOutcome> TakeDataDirectoryLock,
    IEnvironmentVariableReader EnvironmentVariables)
{
    /// <summary>
    /// The seams <c>surl</c> uses too: socket listeners, the disk probe and lock, and the process's
    /// environment.
    /// </summary>
    public static SurlServerHostSeams Production { get; } = new(
        CreateSocketListenerFactory, DataDirectoryProbe.CanOpen, DataDirectoryLock.Take, new ProcessEnvironmentVariableReader())
    {
        IntermediateStoreLeases = new IntermediateStoreLeases(),
    };

    /// <summary>
    /// Counts the intermediates served chains put into the user's intermediate store, shared by every server this
    /// process starts through <see cref="Production"/>, so one ending never removes what another still serves (ADR-0208).
    /// </summary>
    public IntermediateStoreLeases? IntermediateStoreLeases { get; init; }

    /// <summary>The file system a data directory is served through; the disk when <see langword="null"/>.</summary>
    public IContentFileSystem? DataDirectoryFileSystem { get; init; }

    /// <summary>
    /// Reads a file's bytes at start, by its path as given; the disk when <see langword="null"/>.
    /// The command-line parse reads every <c>-K</c>/<c>--config</c> file through it, those in
    /// <see cref="SurlServerOptions.ConfigFiles"/> included, and the composition reads through it
    /// every file listed on <see cref="SurlServerCompositionSeams.ReadStartFile"/>.
    /// </summary>
    public Func<string, byte[]>? ReadStartFile { get; init; }

    /// <summary>Creates a <see cref="SocketListenerFactory"/> securing connections with <paramref name="tlsSettings"/>, timed by <paramref name="timeProvider"/>.</summary>
    /// <param name="tlsSettings">The server's TLS settings, or <see langword="null"/> for none.</param>
    /// <param name="timeProvider">The instance's clock.</param>
    /// <returns>The factory.</returns>
    internal static IListenerFactory CreateSocketListenerFactory(ServerTlsSettings? tlsSettings, TimeProvider timeProvider) =>
        new SocketListenerFactory(tlsSettings, timeProvider);
}
