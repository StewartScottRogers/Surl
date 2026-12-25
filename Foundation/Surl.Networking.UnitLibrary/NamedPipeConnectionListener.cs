using System.IO.Pipes;
using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// Listens for connections on the Windows named pipe a listen URL names in
/// <see cref="Surl.Protocol.Abstractions.ListenUrl.NamedPipe"/> and hands each one out as an
/// <see cref="IConnection"/> (ADR-0217, decisions 4 to 6 and 8).
/// </summary>
/// <remarks>
/// <para>
/// The first instance is created with <see cref="PipeOptions.FirstPipeInstance"/>, so a pipe that
/// exists already is refused <see cref="ListenerBindFailure.AddressInUse"/>. Every instance is created
/// with <see cref="PipeOptions.CurrentUserOnly"/>, whose access rule admits the process token's owner
/// alone (the user's SID, or <c>BUILTIN\Administrators</c> when the process is elevated);
/// one instance waits for a client at a time, and the next is created before an accepted one is handed
/// out, so a second client never finds the pipe busy. When the system refuses another instance the
/// listener waits, retrying, until a connection closes.
/// </para>
/// <para>
/// A bind off Windows is refused <see cref="ListenerBindFailure.NamedPipeUnsupported"/>. The decisions
/// live in <see cref="NamedPipeBindRules"/>; the real pipe is exercised by Windows-only tests.
/// <see cref="AcceptAsync"/> is meant for one caller at a time. An accept cut off by its token at the
/// instant a client connects can leave that client connected to the waiting instance.
/// </para>
/// </remarks>
public sealed class NamedPipeConnectionListener : IConnectionListener
{
    private const int FirstInstanceAttempts = 5;

    // A buffered pipe: with none a write waits for the other end to read it, which would lock a
    // client and a server that each write before they read.
    private const int BufferBytes = 65536;

    private static readonly TimeSpan InstanceRetryPause = TimeSpan.FromMilliseconds(50);

    private readonly string pipeName;
    private readonly Func<string, bool, NamedPipeServerStream> createInstance;
    private readonly ServerTlsHandshake? tlsHandshake;
    private readonly TimeProvider timeProvider;
    private readonly Lock gate = new();
    private NamedPipeServerStream? waiting;
    private bool disposed;

    private NamedPipeConnectionListener(
        ListenUrl listenUrl,
        string pipeName,
        NamedPipeServerStream firstInstance,
        Func<string, bool, NamedPipeServerStream> createInstance,
        ServerTlsSettings? tlsSettings,
        TimeProvider timeProvider)
    {
        ListenUrl = listenUrl with { NamedPipe = new NamedPipeAddress(pipeName) };
        this.pipeName = pipeName;
        waiting = firstInstance;
        this.createInstance = createInstance;
        tlsHandshake = ServerTlsHandshake.ForListener(tlsSettings, listenUrl);
        this.timeProvider = timeProvider;
        BoundEndPoints = [new NamedPipePeer(pipeName)];
    }

    /// <summary>
    /// The listen URL with <see cref="Surl.Protocol.Abstractions.ListenUrl.NamedPipe"/> holding the
    /// pipe's real name, so a <c>*</c> is resolved.
    /// </summary>
    public ListenUrl ListenUrl { get; }

    /// <inheritdoc/>
    public IReadOnlyList<EndPoint> BoundEndPoints { get; }

    /// <summary>
    /// Binds the pipe <paramref name="listenUrl"/> names in <see cref="Surl.Protocol.Abstractions.ListenUrl.NamedPipe"/>
    /// and starts listening for connections.
    /// </summary>
    /// <param name="listenUrl">What to listen on; its <see cref="Surl.Protocol.Abstractions.ListenUrl.NamedPipe"/> is set.</param>
    /// <param name="tlsSettings">The TLS settings for accepted connections, or <see langword="null"/> for connections that cannot be secured.</param>
    /// <param name="cancellationToken">Cuts the start off.</param>
    /// <param name="timeProvider">Times each accepted connection's closes; <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    /// <param name="random">Chooses the name for <c>*</c>; <see langword="null"/> for <see cref="Random.Shared"/>.</param>
    /// <returns>The listener; its <see cref="ListenUrl"/> names the pipe's real name.</returns>
    /// <exception cref="ArgumentException"><paramref name="listenUrl"/> names no named pipe.</exception>
    /// <exception cref="ListenerBindException">
    /// Off Windows, <see cref="ListenerBindFailure.NamedPipeUnsupported"/>; on it, the pipe exists
    /// already (<see cref="ListenerBindFailure.AddressInUse"/>) or could not be created.
    /// </exception>
    public static ValueTask<NamedPipeConnectionListener> StartAsync(
        ListenUrl listenUrl,
        ServerTlsSettings? tlsSettings,
        CancellationToken cancellationToken,
        TimeProvider? timeProvider = null,
        Random? random = null) =>
        StartAsync(listenUrl, tlsSettings, cancellationToken, timeProvider, random, OperatingSystem.IsWindows(), CreateInstance);

    // The seams: the platform, and how an instance is made, so the fast tests reach every arm anywhere.
    internal static ValueTask<NamedPipeConnectionListener> StartAsync(
        ListenUrl listenUrl,
        ServerTlsSettings? tlsSettings,
        CancellationToken cancellationToken,
        TimeProvider? timeProvider,
        Random? random,
        bool isWindows,
        Func<string, bool, NamedPipeServerStream> createInstance)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        var address = listenUrl.NamedPipe
            ?? throw new ArgumentException("The listen URL names no named pipe.", nameof(listenUrl));
        cancellationToken.ThrowIfCancellationRequested();

        if (NamedPipeBindRules.FindRefusalBeforeBinding(isWindows) is { } refusal)
        {
            throw new ListenerBindException(listenUrl, null, refusal, null);
        }

        var (name, firstInstance) = CreateFirstInstance(listenUrl, address, random ?? Random.Shared, createInstance);

        return ValueTask.FromResult(
            new NamedPipeConnectionListener(listenUrl, name, firstInstance, createInstance, tlsSettings, timeProvider ?? TimeProvider.System));
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The listener was disposed.</exception>
    /// <exception cref="IOException">The waiting instance failed; the next call creates another.</exception>
    public async ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var instance = await WaitingInstanceAsync(cancellationToken);

        try
        {
            await instance.WaitForConnectionAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw FailedWait(instance, exception);
        }

        // The next instance exists before this connection is handed out, so a second client finds
        // the pipe listening; when the system refuses one, the next accept waits for it.
        lock (gate)
        {
            waiting = TryCreateWaitingInstance();
        }

        return ConnectionOver(instance, BoundEndPoints[0], new NamedPipeTransportControl(instance), tlsHandshake, timeProvider);
    }

    // The connection an accepted instance is handed out as; a seam, so a fast test on any platform
    // drives it over a stream that is not a pipe. .NET does not say a PipeStream may be read again
    // after a cancelled read, so no read of the instance is ever cancelled (BL-3012).
    internal static IConnection ConnectionOver(
        Stream instance,
        EndPoint peer,
        IConnectionTransportControl control,
        ServerTlsHandshake? tlsHandshake,
        TimeProvider timeProvider) =>
        new StreamConnection(new UncancelledReadStream(instance), peer, peer, control, tlsHandshake, timeProvider);

    /// <summary>
    /// Stops listening and closes the waiting instance. Connections already accepted are unaffected;
    /// the pipe disappears when the last of them closes. Calling it twice is harmless.
    /// </summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            disposed = true;
            waiting?.Dispose();
            waiting = null;
        }

        return ValueTask.CompletedTask;
    }

    // The instance that waits for the next client; the one made by the last accept, or a new one
    // once the system lets another exist. A refused instance is waited out, so no client is accepted
    // above the pipe's own ceiling until a connection closes (ADR-0217, decision 8).
    private async ValueTask<NamedPipeServerStream> WaitingInstanceAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                waiting ??= TryCreateWaitingInstance();

                if (waiting is not null)
                {
                    return waiting;
                }
            }

            await Task.Delay(InstanceRetryPause, timeProvider, cancellationToken);
        }
    }

    private NamedPipeServerStream? TryCreateWaitingInstance()
    {
        try
        {
            return createInstance(pipeName, false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Closes the instance that failed, and names the failure: a disposed listener, or the pipe.
    private Exception FailedWait(NamedPipeServerStream instance, Exception exception)
    {
        lock (gate)
        {
            waiting = null;
            instance.Dispose();

            return disposed
                ? new ObjectDisposedException(nameof(NamedPipeConnectionListener))
                : new IOException("The named pipe could not accept a client.", exception);
        }
    }

    private static (string Name, NamedPipeServerStream Instance) CreateFirstInstance(
        ListenUrl listenUrl, NamedPipeAddress address, Random random, Func<string, bool, NamedPipeServerStream> createInstance)
    {
        var attempts = address.IsChosenName ? FirstInstanceAttempts : 1;

        for (var attempt = 1; ; attempt++)
        {
            var name = address.IsChosenName ? NamedPipeBindRules.ChooseName(random) : address.Name;

            try
            {
                return (name, createInstance(name, true));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                var failure = NamedPipeBindRules.ClassifyFirstInstanceFailure(exception);

                if (attempt >= attempts || failure != ListenerBindFailure.AddressInUse)
                {
                    throw new ListenerBindException(listenUrl, new NamedPipePeer(name), failure, exception);
                }
            }
        }
    }

    // Creates one instance: the first with FILE_FLAG_FIRST_PIPE_INSTANCE, all with the token owner's
    // access alone and as many instances as the system allows (ADR-0217, decisions 5, 6 and 8).
    private static NamedPipeServerStream CreateInstance(string name, bool first) => new(
        name,
        PipeDirection.InOut,
        NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None),
        BufferBytes,
        BufferBytes);
}
