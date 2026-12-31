using System.Net;
using System.Security.Cryptography.X509Certificates;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.Amqp0;
using Surl.Extended.Protocol.AzureStorage;
using Surl.Extended.Protocol.Coap;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.GoogleCloudStorage;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.McpServer;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Extended.Protocol.Redis;
using Surl.Extended.Protocol.S3;
using Surl.Extended.Protocol.SocketIo;
using Surl.Kerberos;
using Surl.MailStore;
using Surl.MessageBus;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;
using Surl.Protocol.Ldap;
using Surl.TlsSrp;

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
    /// <c>sftp</c> one with no host key (2), a <c>syslog</c> one without <c>--allow-anonymous</c> or a <c>syslogs</c>
    /// one without it and without <c>--cacert</c> (2), the start files read before the lock (37, 2, or 77 for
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

        // --ws-extended-connect h2 makes every wss listen URL offer ALPN h2 before http/1.1 (ADR-0227 decision 3).
        commandLine = WebSocketExtendedConnectComposition.MarkWssListenUrlsToOfferHttp2(commandLine);

        if ((FindOptionRefusal(commandLine) ?? DnsTransportComposition.FindRefusal(commandLine)) is { } optionRefusal)
        {
            return Refuse(SurlExitCode.FailedInit, optionRefusal);
        }

        // --dns-transport turns each dns listen URL into one per transport (ADR-0092 decision 5).
        commandLine = DnsTransportComposition.ExpandDnsListenUrls(commandLine);

        // --syslog-transport limits each syslog listen URL to its carriers (ADR-0232 decision 2).
        commandLine = SyslogTransportComposition.ExpandSyslogListenUrls(commandLine);

        if (commandLine.DataDirectory is { } dataDirectory && !seams.CanOpenDataDirectory(dataDirectory))
        {
            return Refuse(SurlExitCode.CouldNotReadFile, $"(37) Could not open directory {dataDirectory}");
        }

        return await ComposeAvailableAsync(commandLine, seams, cancellationToken);
    }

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
    // then an scp or sftp one with no host key to serve (ADR-0051, decision 4), then a syslog or
    // syslogs one nobody may send to (ADR-0232, decision 3): each refused
    // before any listener binds. A scheme no server answers never gets here: every scheme
    // ListenUrlParser accepts is registered, and it refuses every other one with (1).
    private static SurlServerStart? FindListenUrlRefusal(SurlCommandLine commandLine)
    {
        if (ServerTlsComposition.FindListenUrlWithoutCertificate(commandLine) is { } uncertified)
        {
            return Refuse(SurlExitCode.CertificateProblem, FormatMissingCertificate(uncertified));
        }

        if (SshHostKeyComposition.FindListenUrlWithoutHostKey(commandLine) is { } keyless)
        {
            return Refuse(SurlExitCode.FailedInit, SshHostKeyComposition.FormatMissingHostKey(keyless));
        }

        return SyslogTransportComposition.FindRefusal(commandLine) is { } unsendable
            ? Refuse(SurlExitCode.FailedInit, unsendable)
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

        var contentStore = ComposeContentStore(commandLine, fileSystem, instruments.Events, instruments.Faults, shares, buckets!, seams.TimeProvider, linkClock: seams.TimeProvider);
        if (ContentShareComposition.PrepareBucketFolders(commandLine, contentStore, fileSystem) is { } bucketFailure)
        {
            return Refuse(SurlExitCode.CouldNotReadFile, bucketFailure);
        }

        return await LockThenComposeAsync(
            commandLine, seams, fileSystem, contentStore, authentication, busConfiguration, instruments, cancellationToken);
    }

    private static ProtocolServerRegistration[] AllRegistrations() =>
        [.. ProtocolServerRegistrations.Original, .. ExtendedProtocolServers.Registrations];
}
