using Surl.Composition.Stores;
using Surl.MailStore;
using Surl.Protocol.Ldap;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.Amqp0;
using Surl.Extended.Protocol.Coap;
using Surl.Extended.Protocol.SocketIo;
using Surl.Extended.Protocol.AzureStorage;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.GoogleCloudStorage;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.McpServer;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Extended.Protocol.Redis;
using Surl.Extended.Protocol.S3;
using Surl.Kerberos;
using Surl.MessageBus;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.TlsSrp;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// The ordered start (ADR-0099, decision 2), in this order: the option refusals, the data
/// directory, the content file system, the listen-URL refusals, authentication and host keys (with
/// the other start files read before the lock), the check that each scheme a <c>protocols=</c> list
/// names makes a login, the shares and buckets, the message bus configuration, the content store and
/// its bucket folders, the locks, the service state, the protocol servers (then the AMQP 0-9-1
/// exchanges kept on disk and the stores a test controls) and server TLS, each refusal returned
/// rather than written.
/// </summary>
public static partial class SurlServerComposition
{
    /// <summary>
    /// Runs the ordered start of <paramref name="commandLine"/> up to and including server TLS,
    /// opening no log or trace file: <c>--auth gssapi</c> without <c>--keytab</c>, an
    /// <c>--ssh-ciphers</c> or <c>--ssh-macs</c> name surl cannot offer and <c>--dns-transport</c>
    /// transports that cannot use a <c>dns</c> listen URL's port (2), a data directory that cannot be
    /// opened (37), a listen URL that requires a certificate and has none (58) or an <c>scp</c> or
    /// <c>sftp</c> one with no host key (2), the start files read before the lock (37, 2, or 77 for
    /// the <c>--user-ldap</c> <c>ca-file</c>), a <c>protocols=</c> scheme that makes no login (2),
    /// the shares and buckets (2, or 37 for a share directory that cannot be opened), the message bus
    /// configuration (2), a bucket directory that cannot be opened (37), the data directory's and
    /// writable shares' locks (124 or 23), the service state (37, or 2), the AMQP 0-9-1 exchanges
    /// (37) and server TLS (58, 2 or 77, or 37 for a TLS-SRP file), in that order.
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="seams">What the host hands the composition.</param>
    /// <param name="cancellationToken">
    /// Cancels the start; a start cancelled while loading the service state is refused with
    /// <see cref="SurlExitCode.Ok"/> and no lines, the same clean stop as one while serving.
    /// </param>
    /// <returns>The refusal, or the composed serving, which holds the lock until disposed.</returns>
    public static async Task<SurlServerStart> ComposeAsync(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(seams);

        // Every --proxy listen URL is listened on and checked like any other (a certificate for an https
        // one, ADR-0088 decision 6); its IsProxy mark sends its exchanges to the proxy server.
        commandLine = commandLine with { ListenUrls = [.. commandLine.ListenUrls, .. commandLine.ProxyListenUrls] };

        // --s3-plaintext marks every s3 listen URL plain, so it needs no certificate and the engine
        // serves it without a handshake (ADR-0108 decision 5).
        commandLine = S3PlaintextComposition.MarkS3ListenUrlsPlain(commandLine);

        // --oci-plaintext does the same for every oci listen URL (ADR-0115 decision 6).
        commandLine = OciPlaintextComposition.MarkOciListenUrlsPlain(commandLine);

        // --az-plaintext does the same for every az listen URL (ADR-0109 decision 6).
        commandLine = AzPlaintextComposition.MarkAzListenUrlsPlain(commandLine);

        // --gs-plaintext does the same for every gs listen URL (ADR-0110 decision 5).
        commandLine = GsPlaintextComposition.MarkGsListenUrlsPlain(commandLine);

        if ((FindOptionRefusal(commandLine) ?? DnsTransportComposition.FindRefusal(commandLine)) is { } optionRefusal)
        {
            return Refuse(SurlExitCode.FailedInit, optionRefusal);
        }

        // --dns-transport turns each dns listen URL into one per transport (ADR-0092 decision 5).
        commandLine = DnsTransportComposition.ExpandDnsListenUrls(commandLine);

        if (commandLine.DataDirectory is { } dataDirectory && !seams.CanOpenDataDirectory(dataDirectory))
        {
            return Refuse(SurlExitCode.CouldNotReadFile, $"(37) Could not open directory {dataDirectory}");
        }

        return await ComposeAvailableAsync(commandLine, seams, cancellationToken);
    }

    /// <summary>
    /// Formats the <c>(45)</c> or <c>(6)</c> message for a listener that could not bind, after
    /// the <c>surl: </c> prefix (ADR-0007 section 5).
    /// </summary>
    /// <param name="bindFailure">The failure the listener factory threw.</param>
    /// <returns>The message.</returns>
    public static string FormatBindFailure(ListenerBindException bindFailure)
    {
        ArgumentNullException.ThrowIfNull(bindFailure);
        var listenUrl = bindFailure.ListenUrl;
        if (bindFailure.Failure == ListenerBindFailure.HostNotFound)
        {
            return $"(6) Could not resolve host: {listenUrl.Host}";
        }

        if (listenUrl.UnixSocket is { } unixSocket)
        {
            var unixMessage = FormatUnixSocketBindFailure(bindFailure.Failure, unixSocket);
            if (unixMessage is not null)
            {
                return unixMessage;
            }
        }

        var address = bindFailure.EndPoint is IPEndPoint endPoint ? endPoint.Address.ToString() : listenUrl.Host;
        var bracketed = address.Contains(':', StringComparison.Ordinal) ? $"[{address}]" : address;
        return $"(45) Could not bind {listenUrl.Scheme}://{bracketed}:{listenUrl.Port}/: {DescribeBindFailure(bindFailure.Failure)}";
    }

    /// <summary>
    /// Formats the <c>(58)</c> message for a listen URL that requires a certificate with neither
    /// <c>--cert</c> nor <c>--self-signed</c>
    /// (<see cref="ServerTlsComposition.FindListenUrlWithoutCertificate"/>), after the <c>surl: </c>
    /// prefix, the URL written as the status line writes it, with the port as given (ADR-0032,
    /// section 10). A <c>coaps</c> URL's message also offers <c>--user</c> for a pre-shared key.
    /// </summary>
    /// <param name="listenUrl">The first such listen URL.</param>
    /// <returns>The message.</returns>
    public static string FormatMissingCertificate(ListenUrl listenUrl)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        var url = ListenerStatusLine.FormatBoundListenUrl(listenUrl with { BoundPort = listenUrl.Port });
        if (string.Equals(listenUrl.Scheme, "coaps", StringComparison.Ordinal))
        {
            return $"(58) {url} needs a certificate or an account: "
                + "give --cert <file>, --self-signed for a throwaway one, or --user <name:key> for a pre-shared key";
        }

        return $"(58) {url} needs a certificate: "
            + "give --cert <file>, or --self-signed for a throwaway one";
    }

    // ADR-0094, decisions 3 and 5: the three refusals made before a Unix socket is bound.
    private static string? FormatUnixSocketBindFailure(ListenerBindFailure failure, UnixSocketAddress unixSocket) => failure switch
    {
        ListenerBindFailure.UnixSocketPathTooLong =>
            $"(45) Unix socket path too long: '{unixSocket.Name}' is {System.Text.Encoding.UTF8.GetByteCount(unixSocket.Name)} bytes"
            + $" and this platform allows {UnixSocketBindRules.MaximumPathBytes(OperatingSystem.IsMacOS())}",
        ListenerBindFailure.AddressInUse => $"(45) Could not bind {unixSocket.Name}: the path exists already",
        ListenerBindFailure.AbstractUnixSocketUnsupported => "(45) Abstract Unix socket names exist only on Linux",
        _ => null,
    };

    private static string DescribeBindFailure(ListenerBindFailure failure) => failure switch
    {
        ListenerBindFailure.AddressInUse => "Address already in use",
        ListenerBindFailure.AddressNotAvailable => "Address not available",
        ListenerBindFailure.PermissionDenied => "Permission denied",
        _ => "Bind failed",
    };

    private static SurlServerStart Refuse(SurlExitCode exitCode, params string[] lines) =>
        new(new SurlStartFailure(exitCode, lines), null);

    // A route the mail store refuses, or a store registered wrongly, is a mistake in the options (2); a file a store
    // could not read is (37).
    private static SurlServerStart RefuseLoad(string failureMessage, bool isStoreRegistrationRefusal = false) =>
        new(
            new SurlStartFailure(
                failureMessage.StartsWith("(2)", StringComparison.Ordinal) ? SurlExitCode.FailedInit : SurlExitCode.CouldNotReadFile,
                [failureMessage])
            {
                IsStoreRegistrationRefusal = isStoreRegistrationRefusal,
            },
            null);

    // --auth gssapi without --keytab (ADR-0057, decision 1), then an --ssh-ciphers or --ssh-macs
    // name surl cannot offer (ADR-0066): the first refusal of the options' consistency.
    private static string? FindOptionRefusal(SurlCommandLine commandLine) =>
        KeytabComposition.IsGssapiWithoutKeytab(commandLine)
            ? "(2) --auth gssapi needs --keytab"
            : SshAlgorithmComposition.FindRefusal(commandLine);

    // A listen URL that requires a certificate and has none to serve (ADR-0032, section 10),
    // then an scp or sftp one with no host key to serve (ADR-0051, decision 4): each refused
    // before any listener binds. A scheme no server answers never gets here: every scheme
    // ListenUrlParser accepts is registered, and it refuses every other one with (1).
    private static SurlServerStart? FindListenUrlRefusal(SurlCommandLine commandLine)
    {
        if (ServerTlsComposition.FindListenUrlWithoutCertificate(commandLine) is { } uncertified)
        {
            return Refuse(SurlExitCode.CertificateProblem, FormatMissingCertificate(uncertified));
        }

        return SshHostKeyComposition.FindListenUrlWithoutHostKey(commandLine) is { } keyless
            ? Refuse(SurlExitCode.FailedInit, SshHostKeyComposition.FormatMissingHostKey(keyless))
            : null;
    }

    private static async Task<SurlServerStart> ComposeAvailableAsync(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams, CancellationToken cancellationToken)
    {
        var fileSystem = ComposeContentFileSystem(
            commandLine,
            seams.TimeProvider,
            seams.DataDirectoryFileSystem ?? new DiskContentFileSystem(),
            seams.ContentWithoutDataDirectory);
        // One event stream and one fault plan per instance, never static (ADR-0124, decisions 1 and 4).
        var instruments = new EventStreamAndFaultPlan(
            new SurlEventStream(seams.TimeProvider), FaultPlanComposition.Compose(commandLine.Faults));
        // A host's own protocol server may declare its listen URLs implicit TLS (BL-2540), so they are checked too.
        var withAdditionalListenUrls = commandLine with
        {
            ListenUrls = [.. commandLine.ListenUrls, .. seams.AdditionalProtocolServers.SelectMany(additional => additional.ListenUrls)],
        };
        if (FindListenUrlRefusal(withAdditionalListenUrls) is { } refusal)
        {
            return refusal;
        }

        var (authentication, failure) = ComposeAuthentication(commandLine, seams, instruments);
        if (authentication is null)
        {
            return new SurlServerStart(failure, null);
        }

        // A protocols= list naming a scheme whose server makes no login (ADR-0102 decision 4.3, BL-1483).
        if (SchemeLoginCheck.FindRefusal(
                authentication.Mailboxes.MailboxProtocols,
                commandLine,
                AllRegistrations()) is { } noLogin)
        {
            return Refuse(SurlExitCode.FailedInit, noLogin);
        }

        // The shares, their access and the buckets, once the groups are expanded (ADR-0102 decision 5).
        var (shares, buckets, shareExitCode, shareFailureMessage) = ContentShareComposition.Compose(
            commandLine,
            authentication.AccountGroups,
            seams.CanOpenShareDirectory ?? DataDirectoryProbe.CanOpen,
            seams.ShareFileSystem ?? new DiskContentFileSystem());
        if (shares is null)
        {
            return Refuse(shareExitCode, shareFailureMessage!);
        }

        // The topics, queues, topic maps and topic access, once the groups are expanded (ADR-0102 decision 5).
        var (busConfiguration, busFailureMessage) = MessageBusComposition.Compose(commandLine, authentication.AccountGroups);
        if (busConfiguration is null)
        {
            return Refuse(SurlExitCode.FailedInit, busFailureMessage!);
        }

        var contentStore = ComposeContentStore(commandLine, fileSystem, instruments.Events, instruments.Faults, shares, buckets!, seams.TimeProvider);
        if (ContentShareComposition.PrepareBucketFolders(commandLine, contentStore, fileSystem) is { } bucketFailure)
        {
            return Refuse(SurlExitCode.CouldNotReadFile, bucketFailure);
        }

        return await LockThenComposeAsync(
            commandLine, seams, fileSystem, contentStore, authentication, busConfiguration, instruments, cancellationToken);
    }

    private static ProtocolServerRegistration[] AllRegistrations() =>
        [.. ProtocolServerRegistrations.Original, .. ExtendedProtocolServers.Registrations];

    // Mailboxes, authentication, groups, shared folders, proxy authentication, host keys and the control
    // token are composed and checked before the lock is taken and any listener binds (ADR-0032, sections 1
    // and 2; ADR-0051, decisions 4 and 6; ADR-0057, decision 1).
    private static (ComposedAuthentication? Authentication, SurlStartFailure? Failure) ComposeAuthentication(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams, EventStreamAndFaultPlan instruments)
    {
        var readStartFile = seams.ReadStartFile ?? File.ReadAllBytes;

        // The --mailbox-files, read before the accounts their mailboxes join (ADR-0102 decision 5); the
        // extended schemes their protocols= may name are listed only when there is a file to read.
        var (mailboxes, mailboxExitCode, mailboxFailureMessage) = MailboxComposition.Compose(
            commandLine,
            readStartFile,
            commandLine.MailboxFiles.Count == 0
                ? []
                : ComposeExtendedSchemes(seams.AreExtensionsTurnedOn, seams.ComposeExtendedProtocolServers, seams.TimeProvider),
            SchemeLoginCheck.SchemesWithoutLogin(AllRegistrations()));
        if (mailboxes is null)
        {
            return (null, new SurlStartFailure(mailboxExitCode, [mailboxFailureMessage!]));
        }

        var directoryNotes = new DirectoryNoteSink();
        var (policy, accountNames, skippedKeytabEntries, exitCode, failureMessage) = AuthenticationComposition.Compose(
            commandLine, readStartFile, seams.TimeProvider, instruments.Events, instruments.Faults, mailboxes.Accounts,
            seams.LdapDirectoryConnector, directoryNotes.Write);
        if (policy is null)
        {
            return (null, new SurlStartFailure(exitCode, [failureMessage!]));
        }

        // The groups, expanded over every account once --user-file is read (ADR-0102 decisions 4.1 and 5).
        var (accountGroups, groupFailureMessage) = CommandLineAccountGroups.Compose(
            commandLine.Groups, accountNames, takesUnknownNamesAsDirectoryAccounts: commandLine.UserLdap is not null);
        if (accountGroups is null)
        {
            return (null, new SurlStartFailure(SurlExitCode.FailedInit, [groupFailureMessage!]));
        }

        // The shared folders' members, expanded now the groups are (ADR-0102 decision 1.6).
        if (mailboxes.ComposeSharedFolders(commandLine, accountGroups) is { } sharedFolderFailure)
        {
            return (null, new SurlStartFailure(SurlExitCode.FailedInit, [sharedFolderFailure]));
        }

        // The proxy's own accounts, never the origin's (ADR-0088 decision 5).
        var (proxyPolicy, proxyExitCode, proxyFailureMessage) = AuthenticationComposition.ComposeProxyPolicy(
            commandLine, readStartFile, seams.TimeProvider, instruments.Events, instruments.Faults);
        if (proxyPolicy is null)
        {
            return (null, new SurlStartFailure(proxyExitCode, [proxyFailureMessage!]));
        }

        var (sshHostKeys, hostKeyExitCode, hostKeyFailureMessage) = SshHostKeyComposition.Compose(commandLine, readStartFile);
        if (sshHostKeys is null)
        {
            return (null, new SurlStartFailure(hostKeyExitCode, [hostKeyFailureMessage!]));
        }

        // The control token file, the last start file read before the data-directory lock (ADR-0124 decision 7).
        // After the lock, ComposeServing reads the server TLS files.
        var (controlToken, controlExitCode, controlFailureMessage) = ControlComposition.ReadToken(commandLine, readStartFile);
        return controlFailureMessage is not null
            ? (null, new SurlStartFailure(controlExitCode, [controlFailureMessage]))
            : (new ComposedAuthentication(
                policy,
                accountNames,
                accountGroups,
                skippedKeytabEntries,
                sshHostKeys,
                mailboxes,
                new SchemeAuthenticationPolicies(
                    policy, seams.TimeProvider, instruments.Events, instruments.Faults, commandLine.GivenAuthenticationMethods is not null))
            {
                ProxyPolicy = proxyPolicy,
                DirectoryNotes = directoryNotes,
                ControlToken = controlToken,
            }, null);
    }

    private static async Task<SurlServerStart> LockThenComposeAsync(
        SurlCommandLine commandLine,
        SurlServerCompositionSeams seams,
        IContentFileSystem fileSystem,
        ContentStore contentStore,
        ComposedAuthentication authentication,
        MessageBusConfiguration busConfiguration,
        EventStreamAndFaultPlan instruments,
        CancellationToken cancellationToken)
    {
        var dataDirectoryLock = TakeEveryLock(commandLine, seams);
        if (dataDirectoryLock.FailureMessage is { } lockFailure)
        {
            return Refuse(dataDirectoryLock.ExitCode, lockFailure);
        }

        // The lock is handed to the composed serving, or released when the start ends any other way.
        SurlServerStart? start = null;
        try
        {
            start = await ComposeUnderTheLockAsync(
                commandLine, seams, fileSystem, contentStore, authentication, busConfiguration, instruments, dataDirectoryLock.Holder, cancellationToken);
            return start;
        }
        finally
        {
            if (start?.Serving is null)
            {
                dataDirectoryLock.Holder?.Dispose();
            }
        }
    }

    // The --directory lock, then the lock of every share that is not read-only, in command-line order (ADR-0031 decision 7, BL-1380).
    // The first refusal releases every lock taken before it; otherwise one holder releases them all.
    private static DataDirectoryLockOutcome TakeEveryLock(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams)
    {
        var paths = new List<string>();
        if (commandLine.DataDirectory is { } dataDirectory)
        {
            paths.Add(dataDirectory);
        }

        paths.AddRange(commandLine.Shares.Where(share => !share.IsReadOnly).Select(share => share.Path));
        if (paths.Count == 0)
        {
            return DataDirectoryLockOutcome.NoLock;
        }

        var held = new List<IDisposable>();
        foreach (var path in paths)
        {
            var outcome = seams.TakeDataDirectoryLock(path);
            if (outcome.Holder is null)
            {
                ReleaseAll(held);
                return outcome;
            }

            held.Add(outcome.Holder);
        }

        return DataDirectoryLockOutcome.Taken(new HeldLocks(held));
    }

    private static void ReleaseAll(List<IDisposable> held)
    {
        foreach (var holder in held)
        {
            holder.Dispose();
        }
    }

    private sealed class HeldLocks(List<IDisposable> held) : IDisposable
    {
        public void Dispose() => ReleaseAll(held);
    }

    // The SOCKS5 server's GSS-API login (BL-1066): over the authentication policy's --keytab acceptor, so the
    // keytab is read once and the instance has one replay cache (ADR-0057 amendment 5), and the service name
    // rcmd that curl's --socks5-gssapi-service defaults to. None without a keytab.
    private static Surl.Protocol.Socks.SocksGssApiLogin? ComposeSocksGssApiLogin(KerberosAcceptor? acceptor) =>
        acceptor is null ? null : new Surl.Protocol.Socks.SocksGssApiLogin(acceptor, Surl.Protocol.Socks.SocksGssApiLogin.DefaultService);

    private static async Task<SurlServerStart> ComposeUnderTheLockAsync(
        SurlCommandLine commandLine,
        SurlServerCompositionSeams seams,
        IContentFileSystem fileSystem,
        ContentStore contentStore,
        ComposedAuthentication authentication,
        MessageBusConfiguration busConfiguration,
        EventStreamAndFaultPlan instruments,
        IDisposable? dataDirectoryLock,
        CancellationToken cancellationToken)
    {
        var isTlsUpgradeAvailable = ServerTlsComposition.IsTlsUpgradeAvailable(commandLine);
        var registry = new StoreRegistry();
        var walk = new StoreLoadWalk(registry, fileSystem, commandLine.DataDirectory);
        (ServiceState? State, string? FailureMessage) loaded;
        try
        {
            loaded = await LoadServiceStateAsync(
                registry,
                walk,
                commandLine,
                fileSystem,
                authentication.SchemePolicies.For("ldap"),
                authentication.AccountNames,
                isTlsUpgradeAvailable,
                seams.TimeProvider,
                instruments.Events,
                instruments.Faults,
                cancellationToken,
                authentication.Mailboxes.MailDomains,
                busConfiguration);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped before serving began: the same clean stop as one while serving.
            return Refuse(SurlExitCode.Ok);
        }

        if (loaded.State is null)
        {
            return RefuseLoad(loaded.FailureMessage!);
        }

        var boundProxyEndPoints = new BoundProxyEndPoints();
        var originConnector = ComposeOriginConnector(commandLine, seams, boundProxyEndPoints);
        var services = new ComposedProtocolServices(
            contentStore,
            loaded.State,
            authentication.Policy,
            seams.TimeProvider,
            authentication.SshHostKeys.HostKeys,
            SshAlgorithmComposition.Compose(authentication.SshHostKeys.HostKeys.SignatureAlgorithms, commandLine),
            isTlsUpgradeAvailable,
            commandLine.WsEcho,
            commandLine.Http3)
        {
            Events = instruments.Events,
            Faults = instruments.Faults,
            AuthenticationPolicyForScheme = authentication.SchemePolicies.For,
            IdleTimeout = ComposeConnectionLimits(commandLine).IdleTimeout,
            AllowsZoneTransfer = commandLine.AllowZoneTransfer,
            MqttHoldSubscriptionCount = commandLine.MqttHoldSubscriptionCount,
            Mqtt5DisconnectsAfterRetained = commandLine.Mqtt5DisconnectAfterRetained,
            Cookies = commandLine.Cookies,
            KafkaFetchCompression = Enum.Parse<KafkaCompressionCodec>(commandLine.KafkaFetchCompression, ignoreCase: true),
            OriginConnector = originConnector,
            ProxyAuthenticationPolicy = authentication.ProxyPolicy,
            SocksGssApiLogin = ComposeSocksGssApiLogin(authentication.Policy.Settings.KerberosAcceptor),
            MailDomains = commandLine.MailDomains,
            IdentifiersForServer = commandLine.RandomSeed is { } seed
                ? new SeededIdentifierRandom(seed).ForServer
                : _ => CryptographicIdentifierRandom.Instance,
        };
        // The account book is held by every instance but is not loaded by the walk; registering it here lets an additional
        // store depend on `accounts` (ADR-0200 decision 4). The registry ComposedStores builds holds the store that resets and snapshots it.
        registry.AddBuiltIn(new LoadedServiceStore<Surl.Authentication.AccountBook>(Surl.Protocol.Abstractions.StoreName.Accounts, [], authentication.Policy.Settings.Accounts));
        var (addedStores, registrationRefusal) = AddAdditionalStores(seams, registry, services);
        if (registrationRefusal is not null)
        {
            return RefuseLoad(registrationRefusal, isStoreRegistrationRefusal: true);
        }

        IProtocolServer[] servers =
        [
            .. ProxyComposition.RouteProxyListeners(
                ComposeProtocolServers(ProtocolServerRegistrations.Original, services), commandLine, originConnector, authentication.ProxyPolicy),
            .. ComposeExtendedProtocolServers(
                seams.AreExtensionsTurnedOn,
                seams.ComposeExtendedProtocolServers,
                new ExtendedProtocolServerServices(services)),
            .. ComposeProtocolServers([.. seams.AdditionalProtocolServers.Select(additional => additional.Registration)], services),
        ];
        RegisterAmqp0Exchanges(registry, servers, commandLine, fileSystem);
        // One walk loads the additional stores and the exchanges together, so a store that depends on `exchanges` loads after them.
        if (await walk.RunAsync(cancellationToken) is { } loadFailure)
        {
            return RefuseLoad(loadFailure);
        }

        var additionalStores = StoreOrdering.DeriveResetOrder(registry.Stores).Where(addedStores.Contains).ToList();

        var served = commandLine with
        {
            ListenUrls = [.. commandLine.ListenUrls, .. seams.AdditionalProtocolServers.SelectMany(additional => additional.ListenUrls)],
        };
        var serving = ComposeServing(
            served,
            seams,
            servers,
            tlsSrpAccounts => ComposeStores(served, servers, loaded.State, contentStore, authentication, services, instruments, additionalStores, tlsSrpAccounts)
                .SavingInto(fileSystem, served.DataDirectory),
            authentication, instruments, services.QuicCertificate, dataDirectoryLock, boundProxyEndPoints, services.RegisterScriptedResponses());
        return serving.Serving is null ? serving : await SeedThenReturnAsync(serving, commandLine, cancellationToken);
    }

    // The host's own stores (ADR-0200 decision 4): created in list order after the built-ins, loaded by a walk of the
    // registry, and returned in the order a reset visits them (what each declares it depends on, then list order). A
    // refusal is the "(2) ..." text the load walk uses; IsRegistrationRefusal says the registration (not a load) was refused.
    private static (IReadOnlyList<ISurlStore> Stores, string? RefusalMessage) AddAdditionalStores(
        SurlServerCompositionSeams seams,
        StoreRegistry registry,
        ComposedProtocolServices services)
    {
        List<ISurlStore> added = [];
        try
        {
            added.AddRange(seams.AdditionalStores.Select(additional => additional.AddTo(registry, services)));
            // The load walk derives this same order; deriving it here marks a cycle or unknown dependency as a registration refusal.
            StoreOrdering.DeriveLoadOrder(registry.Stores);
        }
        catch (StoreRegistrationException failure)
        {
            return ([], $"(2) {failure.Message}");
        }

        return (added, null);
    }

    // The --seed items, in order, once every store is composed and before any listener binds (ADR-0200 decision 5, BL-2489);
    // a refused one ends the start and releases the lock the serving holds.
    private static async Task<SurlServerStart> SeedThenReturnAsync(
        SurlServerStart start, SurlCommandLine commandLine, CancellationToken cancellationToken)
    {
        // Whatever ends the seeds - a refusal or a crash - the serving's lock, certificates and keys are released.
        await using var release = new ServingReleasedUnlessKept(start.Serving!);
        var refusal = await CommandLineStoreSeeds.ApplyAsync(start.Serving!.Stores, commandLine.Seeds, cancellationToken);
        if (refusal is null)
        {
            release.Keep();
            return start;
        }

        return Refuse(SurlExitCode.FailedInit, refusal);
    }


    // Every store a test seeds, resets, snapshots and restores, behind one surface (ADR-0124, decision 3). The keyspace, the
    // zones and the directory exist only when a listen URL serves them (ADR-0158 Amendment 1, BL-1410). Each is registered
    // in the registry ComposedStores is built from, held under the conditions below; the order a reset visits them in is
    // derived from what they declare (StoreOrdering, BuiltInStoreOrder), so the sequence they are registered in does not matter for the built-ins.
    private static ComposedStores ComposeStores(
        SurlCommandLine served,
        IProtocolServer[] servers,
        ServiceState state,
        ContentStore contentStore,
        ComposedAuthentication authentication,
        ComposedProtocolServices services,
        EventStreamAndFaultPlan instruments,
        IReadOnlyList<ISurlStore> additionalStores,
        TlsSrpAccounts? tlsSrpAccounts)
    {
        var registry = new StoreRegistry();
        CoreStoreRegistrations.AddTo(
            registry,
            contentStore,
            state.ObjectMetadataIndex,
            services.GetStore<MailboxStore>(),
            services.GetStore<MessageBus.MessageBus>(),
            authentication.Policy.Settings.Accounts,
            (authentication.ProxyPolicy as Surl.Authentication.AuthenticationPolicy)?.Settings.Accounts,
            instruments.Events,
            services.TimeProvider);
        if (tlsSrpAccounts is not null)
        {
            registry.AddBuiltIn(new TlsSrpAccountStoreRegistration(
                tlsSrpAccounts,
                served.RandomSeed is { } seed ? new SeededIdentifierRandom(seed).ForServer("tls-srp") : CryptographicIdentifierRandom.Instance,
                (change, name) => instruments.Events.Publish(new StoreChangedEvent(StoreKind.TlsSrpAccounts, change, name, null, null))));
        }

        ControlledRedisKeyspace(servers, ServesScheme(served, "redis", "rediss"), services).ForEach(store => registry.AddBuiltIn(store));
        registry.AddBuiltIn(LdapDirectoryStoreRegistration.For(services.GetStore<LdapProtocolServer>()), ServesScheme(served, "ldap", "ldaps"));
        ControlledBrokerAndSessionStores(servers, services, instruments.Events).ForEach(store => registry.AddBuiltIn(store));
        registry.AddBuiltIn(DnsZoneStoreRegistration.For(services.GetStore<DnsZoneSet>()), ServesScheme(served, "dns") && IsDnsComposed(servers));
        registry.AddBuiltIn(
            ScriptedResponseStoreRegistration.For(services.RegisterScriptedResponses(), instruments.Events),
            ServesScheme(served, "http", "https"));
        registry.AddBuiltIn(
            XmppAccountStoreRegistration.For(services.RegisterXmppAccountBook(), instruments.Events),
            ServesScheme(served, "xmpp", "xmpps"));
        registry.AddBuiltIn(
            TelnetScriptStoreRegistration.For(services.RegisterTelnetScript(), instruments.Events),
            ServesScheme(served, "telnet"));
        ControlledUploads(servers, contentStore, instruments.Events).ForEach(store => registry.AddBuiltIn(store));
        additionalStores.ToList().ForEach(store => registry.AddBuiltIn(store));
        return new ComposedStores(registry);
    }

    // The Redis keyspace joins the order after the accounts when a redis server is composed and a redis or rediss
    // listen URL is served (ADR-0158 decision 5); with SURL_EXTENSIONS=0 there is no server and so no store.
    private static List<ISurlStore> ControlledRedisKeyspace(IProtocolServer[] servers, bool isServed, ComposedProtocolServices services) =>
        isServed && servers.OfType<RedisServer>().Any() ? [RedisKeyspaceStoreRegistration.For(services.GetStore<RedisKeyspace>())] : [];

    // The open uploads the composed object servers hold (ADR-0167 decision 3), after the content their temporary files live in.
    private static List<ISurlStore> ControlledUploads(IProtocolServer[] servers, ContentStore content, SurlEventStream events) =>
        [.. new[]
        {
            SameNameStores.Combine(
                StoreKind.Uploads,
                S3UploadStoreRegistration.For([.. servers.OfType<S3ProtocolServer>()], content, events),
                AzureStagedUploadStoreRegistration.For([.. servers.OfType<AzureStorageProtocolServer>()], content, events),
                GcsStagedUploadStoreRegistration.For([.. servers.OfType<GoogleCloudStorageProtocolServer>()], content, events),
                OciUploadStoreRegistration.For([.. servers.OfType<OciRegistryProtocolServer>()], content, events)),
        }.OfType<ISurlStore>()];

    private static bool ServesScheme(SurlCommandLine commandLine, params string[] schemes) =>
        commandLine.ListenUrls.Any(url => schemes.Contains(url.Scheme));

    // ExtendedProtocolServers registers the datagram and the connection DNS server together under the one `dns` scheme, so
    // every composition that has a DNS server has the datagram one; testing for it alone is the same answer, reachable both ways.
    private static bool IsDnsComposed(IProtocolServer[] servers) =>
        servers.OfType<DnsDatagramRoutingProtocolServer>().Any();

    // The broker and session stores the composed servers hold beside the bus (ADR-0159 decision 3, ADR-0167), each only when
    // its server is composed: the AMQP 0-9-1 exchanges, the Kafka producers, then the one sessions entry (MQTT 5 sessions,
    // OCI tokens, MCP OAuth state and sessions, in that order).
    private static List<ISurlStore> ControlledBrokerAndSessionStores(IProtocolServer[] servers, ComposedProtocolServices services, SurlEventStream events) =>
        [.. new[]
        {
            Amqp0ExchangeStoreRegistration.For([.. servers.OfType<Amqp0Broker>()], events),
            KafkaBrokerStoreRegistration.For([.. servers.OfType<KafkaBroker>()], events),
            SameNameStores.Combine(
                StoreKind.Sessions,
                Mqtt5SessionStoreRegistration.For([.. servers.OfType<Mqtt5Broker>()], events),
                OciTokenStoreRegistration.For([.. servers.OfType<OciRegistryProtocolServer>()], events),
                McpSessionStoreRegistration.For([.. servers.OfType<McpProtocolServer>()], events),
                SignalRSessionStore(servers, events),
                SocketIoSessionStore(servers, events),
                CoapSessionStore(servers, services, events)),
        }.OfType<ISurlStore>()];

    // The live SignalR connections, Socket.IO sessions and CoAP observers and block-wise uploads join the one sessions entry
    // after the MCP server's (BL-2535). WebTransport holds none: each session echoes its own client only.
    private static DelegateStoreAdapter? SignalRSessionStore(IProtocolServer[] servers, SurlEventStream events)
    {
        var routers = servers.OfType<SignalRHubRoutingProtocolServer>().ToArray();

        return ConnectionSessionStoreRegistration.For(
            "signalr",
            routers.Length > 0,
            () =>
            {
                Array.ForEach(routers, router => router.EndAllConnections());
                return Task.CompletedTask;
            },
            events);
    }

    private static DelegateStoreAdapter? SocketIoSessionStore(IProtocolServer[] servers, SurlEventStream events)
    {
        var listeners = servers.OfType<SocketIoProtocolServer>().ToArray();

        return ConnectionSessionStoreRegistration.For(
            "socketio",
            listeners.Length > 0,
            () =>
            {
                Array.ForEach(listeners, listener => listener.EndAllSessions());
                return Task.CompletedTask;
            },
            events);
    }

    private static DelegateStoreAdapter? CoapSessionStore(IProtocolServer[] servers, ComposedProtocolServices services, SurlEventStream events) =>
        ConnectionSessionStoreRegistration.For(
            "coap", servers.OfType<CoapProtocolServer>().Any(), services.CoapObservations.StopObserversAndDiscardUploadsAsync, events);

    // How the proxies reach origins, over the rule --proxy-allow-origin and the proxy listen URLs make
    // (ADR-0088 decision 2); the host's seam when it gives one.
    private static IOriginConnector ComposeOriginConnector(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams, BoundProxyEndPoints boundProxyEndPoints)
    {
        var rule = ProxyComposition.ComposeAllowedOriginRule(commandLine, boundProxyEndPoints);
        return seams.CreateOriginConnector is { } create ? create(rule) : new SocketOriginConnector(rule, seams.TimeProvider);
    }

    private static SurlServerStart ComposeServing(
        SurlCommandLine commandLine,
        SurlServerCompositionSeams seams,
        IProtocolServer[] servers,
        Func<TlsSrpAccounts?, ComposedStores> composeStores,
        ComposedAuthentication authentication,
        EventStreamAndFaultPlan instruments,
        QuicCertificateSource quicCertificateSource,
        IDisposable? dataDirectoryLock,
        BoundProxyEndPoints boundProxyEndPoints,
        ScriptedHttpResponses? scriptedResponses = null)
    {
        ServerTlsComposition tls;
        try
        {
            tls = ServerTlsComposition.Compose(commandLine, seams.TimeProvider, seams.ReadStartFile);
        }
        catch (TlsFileLoadException failure)
        {
            var (exitCode, lines) = ServerTlsComposition.DescribeTlsFileFailure(failure, commandLine.CaCertificateFile);
            return Refuse(exitCode, lines);
        }
        catch (TlsSrpAccountsException failure)
        {
            return Refuse(failure.ExitCode, failure.Message);
        }

        if (CoapsDtlsCertificate.FindRefusal(commandLine, tls.QuicCertificate) is { } certificateRefusal)
        {
            tls.Dispose();
            return Refuse(SurlExitCode.CertificateProblem, certificateRefusal);
        }

        var stores = composeStores(tls.Settings?.TlsSrpAccounts);

        quicCertificateSource.Certificate = tls.QuicCertificate;
        quicCertificateSource.ClientTrustAnchors = tls.ClientTrustAnchors;
        IProtocolServer[] served = commandLine.Http3 && tls.QuicCertificate is { } quicCertificate
            ? [.. servers, ComposeHttp3ProtocolServer(commandLine, stores.Content, authentication.SchemePolicies.For("https"), quicCertificate, tls.ClientTrustAnchors, seams.TimeProvider, scriptedResponses)]
            : servers;
        return new SurlServerStart(
            null, new ComposedServing(commandLine, seams, served, authentication, instruments, stores, tls, dataDirectoryLock, boundProxyEndPoints));
    }

    // --http3: the HTTP/3 server on every https listen URL's UDP side, sharing the scheme with the
    // HTTP server's https registration, so the engine binds both on one port (ADR-0082, decision 6).
    // With --cacert its handshakes require a client certificate chaining to those anchors (BL-741).
    private static Http3ProtocolServer ComposeHttp3ProtocolServer(
        SurlCommandLine commandLine,
        ContentStore contentStore,
        IAuthenticationPolicy policy,
        QuicServerCertificate quicCertificate,
        IReadOnlyList<X509Certificate2> clientTrustAnchors,
        TimeProvider timeProvider,
        ScriptedHttpResponses? scriptedResponses) =>
        new(
            contentStore,
            policy,
            quicCertificate.Chain,
            quicCertificate.Key,
            ComposeConnectionLimits(commandLine).IdleTimeout,
            clientTrustAnchors.Count == 0 ? null : new QuicClientCertificateTrust(clientTrustAnchors, timeProvider).Trusts,
            commandLine.Cookies)
        {
            ScriptedResponses = scriptedResponses,
        };
}
