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
}
