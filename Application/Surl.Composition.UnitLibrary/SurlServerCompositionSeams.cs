using Surl.Composition.Stores;
using Surl.Content;
using Surl.Networking;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// What a host hands <see cref="SurlServerComposition.ComposeAsync"/> besides the parsed command line
/// (ADR-0099, decision 2): how listeners are started, how the data directory is probed and locked,
/// the one clock, the <c>SURL_EXTENSIONS</c> switch the host read, and the optional seams a test
/// replaces.
/// </summary>
/// <param name="CreateListenerFactory">
/// Creates the factory that starts the listeners, given this start's TLS settings
/// (<see langword="null"/> only when no listen URL needs TLS, as
/// <see cref="ServerTlsComposition.Compose"/> says); <c>surl</c> passes one that creates a
/// <c>SocketListenerFactory</c>.
/// </param>
/// <param name="CanOpenDataDirectory">
/// Tells whether the data directory, as given with <c>--directory</c>, can be opened; never called
/// without <c>--directory</c>. <c>surl</c> passes <see cref="DataDirectoryProbe.CanOpen"/>.
/// </param>
/// <param name="TakeDataDirectoryLock">
/// Takes a directory's <c>.surl/lock</c> (ADR-0031, decision 7), given its path as given: the data
/// directory of <c>--directory</c>, then each <c>--share</c> path that is not read-only, in
/// command-line order; never called with neither. <c>surl</c> passes
/// <see cref="DataDirectoryLock.Take"/>.
/// </param>
/// <param name="TimeProvider">The one clock every exchange runs on.</param>
/// <param name="AreExtensionsTurnedOn">
/// Whether the extended protocol servers are served, as the host read <c>SURL_EXTENSIONS</c>
/// through <see cref="ExtendedProtocolServers.AreTurnedOn"/> (ADR-0083, decision 6).
/// </param>
/// <remarks>
/// Public because more than one host calls it, but not a supported programming interface: it may
/// change in any release (ADR-0099, decision 1).
/// </remarks>
public sealed record SurlServerCompositionSeams(
    Func<ServerTlsSettings?, IListenerFactory> CreateListenerFactory,
    Func<string, bool> CanOpenDataDirectory,
    Func<string, DataDirectoryLockOutcome> TakeDataDirectoryLock,
    TimeProvider TimeProvider,
    bool AreExtensionsTurnedOn)
{
    /// <summary>
    /// The file system the data directory is served and its service state kept through with
    /// <c>--directory</c>; a <see cref="DiskContentFileSystem"/> when <see langword="null"/>, which
    /// is what <c>surl</c> passes.
    /// </summary>
    public IContentFileSystem? DataDirectoryFileSystem { get; init; }

    /// <summary>
    /// The file system served without <c>--directory</c>; a new, empty
    /// <see cref="InMemoryContentFileSystem"/> when <see langword="null"/>, which is what <c>surl</c>
    /// passes. It is how a host serves files its caller supplies in memory.
    /// </summary>
    public IContentFileSystem? ContentWithoutDataDirectory { get; init; }

    /// <summary>
    /// Reads the bytes of a file read at start, given its path as given, before any listener binds:
    /// each <c>--mailbox-file</c>, the <c>--user-file</c>, each <c>--authorized-keys</c> file, the
    /// <c>--keytab</c> file (read again after the data-directory lock), the <c>bind-password-file</c>
    /// and <c>ca-file</c> of <c>--user-ldap</c>, the <c>--proxy-user-file</c>, each
    /// <c>--hostkey</c> and <c>--hostcert</c> file, with <c>--control</c> the
    /// <c>--control-token-file</c> and, only when a listen URL needs TLS, the <c>--cacert</c>,
    /// <c>--cert</c>, <c>--key</c>, <c>--srp-groups</c> and <c>--srp-verifiers</c> files
    /// (<c>--cacert</c> is not read under TLS-SRP). It does not read the <c>-K</c> files, which the
    /// host's command-line parse reads. <see cref="File.ReadAllBytes(string)"/> when
    /// <see langword="null"/>, which is what <c>surl</c> passes.
    /// </summary>
    public Func<string, byte[]>? ReadStartFile { get; init; }

    /// <summary>
    /// Counts, across every start that shares it, the intermediates a served certificate chain puts into the user's
    /// intermediate store, so the last one to end removes them (ADR-0208). One start alone when <see langword="null"/>,
    /// which is what <c>surl</c> passes; <c>Surl.Api</c> passes one shared by every server it starts in the process.
    /// </summary>
    public IntermediateStoreLeases? IntermediateStoreLeases { get; init; }

    /// <summary>
    /// How <c>--user-ldap</c>'s directory is reached (ADR-0149 decision 11), so a test replays a directory in
    /// memory; the TLS client connector over sockets when <see langword="null"/>, which is what <c>surl</c> passes.
    /// </summary>
    public Surl.Authentication.ILdapDirectoryConnector? LdapDirectoryConnector { get; init; }

    /// <summary>
    /// Reads the Unix mode of a file read at start that may hold passwords, given its path as given,
    /// so a file other users can read is warned (ADR-0101, decision 5): today the
    /// <c>-K</c> files and the <c>--user-file</c>. <see langword="null"/> from it means no mode, as on Windows, and no warning.
    /// <see cref="ReadableByOthersWarning.ReadDiskMode(string)"/> when <see langword="null"/>, which is what
    /// <c>surl</c> passes.
    /// </summary>
    public Func<string, UnixFileMode?>? ReadStartFileUnixMode { get; init; }

    /// <summary>
    /// Creates what opens the FTP server's data connections, given this start's TLS settings
    /// (ADR-0052, decision 9); a <c>SocketDataConnectionOpener</c> on the one clock when
    /// <see langword="null"/>, which is what <c>surl</c> passes.
    /// </summary>
    public Func<ServerTlsSettings?, IDataConnectionOpener>? CreateDataConnectionOpener { get; init; }

    /// <summary>
    /// Builds the extended protocol servers while <see cref="AreExtensionsTurnedOn"/>, and is never
    /// called otherwise; <see cref="ExtendedProtocolServers.Compose"/> when <see langword="null"/>,
    /// which is what <c>surl</c> passes.
    /// </summary>
    public Func<ExtendedProtocolServerServices, IReadOnlyList<IProtocolServer>>? ComposeExtendedProtocolServers { get; init; }

    /// <summary>
    /// Creates how the proxies reach origins, given the allowed-origin rule the start composed from
    /// <c>--proxy-allow-origin</c> and the proxy listen URLs (ADR-0088 decision 2); a
    /// <see cref="SocketOriginConnector"/> on the one clock when <see langword="null"/>, which is what
    /// <c>surl</c> passes.
    /// </summary>
    public Func<AllowedOriginRule, IOriginConnector>? CreateOriginConnector { get; init; }

    /// <summary>
    /// Creates how the Oblivious DoH proxy opens its <c>https</c> hop to a target, given the same allowed-origin rule (ADR-0222 decision 4);
    /// a <see cref="SocketOriginTlsConnector"/> on the one clock when <see langword="null"/>, which is what <c>surl</c> passes.
    /// </summary>
    public Func<AllowedOriginRule, IOriginTlsConnector>? CreateOriginTlsConnector { get; init; }

    /// <summary>
    /// The protocol servers a host adds after the original and extended servers, each served on
    /// its own listen URLs after the command line's (ADR-0124, decision 2): how <c>Surl.Api</c>
    /// serves a test's own server. None, which is what <c>surl</c> passes, by default.
    /// </summary>
    public IReadOnlyList<AdditionalProtocolServer> AdditionalProtocolServers { get; init; } = [];

    /// <summary>
    /// The stores a host adds after the built-in stores (ADR-0200, decision 4): each joins the registry in list order,
    /// before any additional protocol server is created, and is loaded, reset, snapshotted and restored with the
    /// built-ins. A name a built-in store has, a name given twice, or a dependency no store registers refuses the start.
    /// None, which is what <c>surl</c> passes, by default.
    /// </summary>
    public IReadOnlyList<AdditionalStore> AdditionalStores { get; init; } = [];

    /// <summary>
    /// Tells whether a <c>--share</c>'s full path opens as a directory (ADR-0101 decision 5 row 19);
    /// <see cref="DataDirectoryProbe.CanOpen"/> when <see langword="null"/>, which is what <c>surl</c> passes.
    /// </summary>
    public Func<string, bool>? CanOpenShareDirectory { get; init; }

    /// <summary>
    /// The file system every <c>--share</c> is read and written through (ADR-0102 decision 2.1: a share is
    /// always on disk); a <see cref="DiskContentFileSystem"/> when <see langword="null"/>, which is what
    /// <c>surl</c> passes.
    /// </summary>
    public IContentFileSystem? ShareFileSystem { get; init; }
}
