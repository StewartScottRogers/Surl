namespace Surl.Protocol.Abstractions;

/// <summary>
/// Why a listener could not bind (ADR-0004, section 6). <c>Surl.Core</c> maps it to the exit code.
/// </summary>
public enum ListenerBindFailure
{
    /// <summary>
    /// Any failure the other values do not name.
    /// </summary>
    Other = 0,

    /// <summary>
    /// Something else is already listening on the address and port, or, for a Unix socket file,
    /// something already stands at its path (ADR-0094, decision 5).
    /// </summary>
    AddressInUse,

    /// <summary>
    /// The address is not one of this machine's, or a Unix socket file's directory does not exist.
    /// </summary>
    AddressNotAvailable,

    /// <summary>
    /// The operating system refused the bind, such as for a privileged port.
    /// </summary>
    PermissionDenied,

    /// <summary>
    /// The host name did not resolve to any address.
    /// </summary>
    HostNotFound,

    /// <summary>
    /// A Unix socket path or abstract name is longer, in UTF-8 bytes, than the platform's
    /// <c>sun_path</c> holds (ADR-0094, decision 5).
    /// </summary>
    UnixSocketPathTooLong,

    /// <summary>
    /// An abstract Unix socket name was asked for on a platform other than Linux, the only one
    /// that has them (ADR-0094, decision 3).
    /// </summary>
    AbstractUnixSocketUnsupported,

    /// <summary>
    /// A Windows named pipe was asked for on a platform other than Windows, where .NET's pipe is
    /// a Unix socket file only .NET clients find (ADR-0217, decision 4).
    /// </summary>
    NamedPipeUnsupported,

    /// <summary>
    /// A named pipe's name is not one the pipe namespace takes: empty, longer than 256 characters,
    /// or holding a backslash, slash or control character (ADR-0217, decision 1).
    /// </summary>
    NamedPipeNameInvalid,

    /// <summary>
    /// A Hyper-V socket was asked for off Windows, or a vsock off Linux (ADR-0218, decision 3).
    /// </summary>
    VmSocketUnsupported,

    /// <summary>
    /// The platform could host the socket family but this machine has none: no vsock kernel modules,
    /// or Hyper-V not enabled (ADR-0218, decision 3).
    /// </summary>
    VmSocketFamilyUnavailable,

    /// <summary>
    /// A Hyper-V service id is not registered under <c>GuestCommunicationServices</c>, or the caller
    /// may not use it; <c>surl</c> never writes the registry (ADR-0218, decision 5).
    /// </summary>
    VmSocketServiceNotRegistered,

    /// <summary>
    /// A virtual machine socket endpoint is not one the grammar of ADR-0218 decision 1 takes.
    /// </summary>
    VmSocketEndpointInvalid,
}
