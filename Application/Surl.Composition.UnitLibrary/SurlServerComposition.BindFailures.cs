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

        var socketMessage = FormatSocketAddressBindFailure(bindFailure);
        if (socketMessage is not null)
        {
            return socketMessage;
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

    // The refusals specific to a listen URL that names a Unix socket, a named pipe or a VM socket instead of a TCP port.
    private static string? FormatSocketAddressBindFailure(ListenerBindException bindFailure) => bindFailure.ListenUrl switch
    {
        { UnixSocket: { } unixSocket } => FormatUnixSocketBindFailure(bindFailure.Failure, unixSocket),
        { NamedPipe: { } namedPipe } => FormatNamedPipeBindFailure(bindFailure.Failure, namedPipe),
        { VmSocket: { } vmSocket } => FormatVmSocketBindFailure(bindFailure, vmSocket),
        _ => null,
    };

    // ADR-0218, decisions 3 and 5: the refusals made when a Hyper-V socket or a vsock is bound.
    private static string? FormatVmSocketBindFailure(ListenerBindException bindFailure, VmSocketAddress vmSocket)
    {
        var isHyperV = vmSocket.Family == VmSocketFamily.HyperV;
        return bindFailure.Failure switch
        {
            ListenerBindFailure.VmSocketUnsupported => isHyperV
                ? "(45) Hyper-V sockets exist only on Windows"
                : "(45) vsock sockets exist only on Linux",
            ListenerBindFailure.VmSocketFamilyUnavailable => isHyperV
                ? "(45) The Hyper-V address family is not available on this machine; enable the Hyper-V feature"
                : "(45) The vsock address family is not available on this machine; load the vsock modules",
            ListenerBindFailure.VmSocketServiceNotRegistered =>
                $"(45) Could not bind {vmSocket.VmSocketText}: {bindFailure.InnerException?.Message ?? "the system refused the bind"}"
                + "; register the service GUID under GuestCommunicationServices first (see --aihelp listen-urls)",
            _ => null,
        };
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

    // ADR-0217, decisions 4 and 5: the refusals made when a named pipe is bound.
    private static string? FormatNamedPipeBindFailure(ListenerBindFailure failure, NamedPipeAddress namedPipe) => failure switch
    {
        ListenerBindFailure.NamedPipeUnsupported => "(45) Windows named pipes exist only on Windows",
        ListenerBindFailure.AddressInUse => $"(45) Could not bind {namedPipe.PipePath}: the pipe exists already",
        ListenerBindFailure.NamedPipeNameInvalid => $"(45) Could not bind {namedPipe.PipePath}: the pipe name is not valid",
        _ => null,
    };

    private static string DescribeBindFailure(ListenerBindFailure failure) => failure switch
    {
        ListenerBindFailure.AddressInUse => "Address already in use",
        ListenerBindFailure.AddressNotAvailable => "Address not available",
        ListenerBindFailure.PermissionDenied => "Permission denied",
        _ => "Bind failed",
    };
}
