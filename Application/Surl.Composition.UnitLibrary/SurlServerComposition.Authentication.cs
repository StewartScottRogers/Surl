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

public static partial class SurlServerComposition
{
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
            commandLine, readStartFile, seams.TimeProvider, instruments.Events, instruments.Faults, policy.Settings.RefusalDelayStop);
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
        var (controlToken, oauth2SigningKey, obliviousDohKey, privacyPassKeys, obliviousHttpKey, wireGuardKeys, lastFileFailure) = ReadLastStartFiles(commandLine, readStartFile, accountNames);
        return lastFileFailure is not null
            ? (null, lastFileFailure)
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
                OAuth2SigningKey = oauth2SigningKey,
                ObliviousDohPrivateKey = obliviousDohKey,
                PrivacyPassKeys = privacyPassKeys,
                ObliviousHttpPrivateKey = obliviousHttpKey,
                WireGuardKeys = wireGuardKeys,
            }, null);
    }

    // The control token file, then the OAuth 2.0 signing key file and the --oauth2-user accounts (ADR-0211 decision 4), then the --odoh-key file (ADR-0222),
    // then the Privacy Pass key files (ADR-0224), then the --ohttp-key file (ADR-0215).
    private static (Surl.Control.ControlToken? ControlToken, Surl.OpenIdProvider.OAuth2SigningKey? SigningKey, byte[]? ObliviousDohKey, PrivacyPassStartKeys? PrivacyPassKeys, byte[]? ObliviousHttpKey, WireGuardStartKeys? WireGuardKeys, SurlStartFailure? Failure) ReadLastStartFiles(
        SurlCommandLine commandLine, Func<string, byte[]> readStartFile, IReadOnlyList<string> accountNames)
    {
        var (controlToken, controlExitCode, controlFailureMessage) = ControlComposition.ReadToken(commandLine, readStartFile);
        if (controlFailureMessage is not null)
        {
            return (null, null, null, null, null, null, new SurlStartFailure(controlExitCode, [controlFailureMessage]));
        }

        var (signingKey, oauth2ExitCode, oauth2FailureMessage) = OAuth2Composition.ReadStartInputs(commandLine, readStartFile, accountNames);
        if (oauth2FailureMessage is not null)
        {
            return (controlToken, signingKey, null, null, null, null, new SurlStartFailure(oauth2ExitCode, [oauth2FailureMessage]));
        }

        var (obliviousDohKey, odohExitCode, odohFailureMessage) = ObliviousDohComposition.ReadKey(commandLine, readStartFile);
        if (odohFailureMessage is not null)
        {
            return (controlToken, signingKey, null, null, null, null, new SurlStartFailure(odohExitCode, [odohFailureMessage]));
        }

        var (privacyPassKeys, privacyPassExitCode, privacyPassFailureMessage) = PrivacyPassComposition.ReadKeys(commandLine, readStartFile);
        if (privacyPassFailureMessage is not null)
        {
            return (controlToken, signingKey, obliviousDohKey, null, null, null, new SurlStartFailure(privacyPassExitCode, [privacyPassFailureMessage]));
        }

        var (obliviousHttpKey, ohttpExitCode, ohttpFailureMessage) = ObliviousHttpComposition.ReadKey(commandLine, readStartFile);
        if (ohttpFailureMessage is not null)
        {
            return (controlToken, signingKey, obliviousDohKey, privacyPassKeys, null, null, new SurlStartFailure(ohttpExitCode, [ohttpFailureMessage]));
        }

        var (wireGuardKeys, wireGuardExitCode, wireGuardFailureMessage) = WireGuardTunnelComposition.ReadKeys(commandLine, readStartFile);

        return (controlToken, signingKey, obliviousDohKey, privacyPassKeys, obliviousHttpKey, wireGuardKeys, wireGuardFailureMessage is null ? null : new SurlStartFailure(wireGuardExitCode, [wireGuardFailureMessage]));
    }
}
