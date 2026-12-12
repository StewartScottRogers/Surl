using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;

namespace Surl.Networking;

/// <summary>
/// Makes the <c>AF_VSOCK</c> socket of a Linux vsock listener (ADR-0218, amendment 2). The .NET socket
/// constructor cannot: its native shim converts only the address families it knows and refuses 40 with
/// <c>AddressFamilyNotSupported</c>. So the descriptor is made by the C library's <c>socket(2)</c> and wrapped
/// in a <see cref="Socket"/> through <see cref="SafeSocketHandle"/>, which accepts a family it does not know
/// (it reports <see cref="AddressFamily.Unknown"/>), then binds, listens, accepts and connects through
/// <see cref="VmSocketEndPoint"/> as for any other socket.
/// </summary>
internal static class VsockSocketFactory
{
    /// <summary>
    /// <c>SOCK_STREAM</c> on Linux (<c>bits/socket_type.h</c>).
    /// </summary>
    public const int StreamType = 1;

    /// <summary>
    /// <c>SOCK_CLOEXEC</c> on Linux (<c>O_CLOEXEC</c>, 02000000 octal), so no child process inherits the descriptor.
    /// </summary>
    public const int CloseOnExecuteFlag = 0x80000;

    /// <summary>
    /// <c>EAFNOSUPPORT</c> on Linux, what <c>socket(2)</c> reports for a family the kernel lacks.
    /// </summary>
    public const int ProtocolFamilyNotSupportedErrno = 97;

    private const int AccessDeniedErrno = 13;
    private const int TooManyOpenFilesErrno = 24;
    private const int NoBufferSpaceErrno = 105;
    private const int ProtocolNotSupportedErrno = 93;
    private const int OutOfMemoryErrno = 12;
    private const int TooManyOpenFilesInSystemErrno = 23;

    /// <summary>
    /// Makes an <c>AF_VSOCK</c> stream socket through the C library.
    /// </summary>
    /// <returns>The socket; the caller owns it.</returns>
    /// <exception cref="SocketException">The system refused to make the socket.</exception>
    [ExcludeFromCodeCoverage(Justification = "It only hands the real C library call to the overload below, and that call exists only on Linux; the Linux Integration vsock tests reach it.")]
    public static Socket Create() => NativeSocketCall.CreateVsockSocket();

    /// <summary>
    /// Makes an <c>AF_VSOCK</c> stream socket from the descriptor <paramref name="openDescriptor"/> gives.
    /// </summary>
    /// <param name="openDescriptor">Makes a descriptor from a domain, a type and a protocol, giving the descriptor or the negated <c>errno</c>.</param>
    /// <param name="wrapHandle">Makes the socket of a handle that owns the descriptor; the real one is the <see cref="Socket"/> constructor.</param>
    /// <returns>The socket; the caller owns it and the descriptor.</returns>
    /// <exception cref="SocketException">The call failed, or the descriptor could not be wrapped.</exception>
    internal static Socket Create(Func<int, int, int, int> openDescriptor, Func<SafeSocketHandle, Socket> wrapHandle)
    {
        ArgumentNullException.ThrowIfNull(openDescriptor);
        ArgumentNullException.ThrowIfNull(wrapHandle);

        var result = openDescriptor(VmSocketBindRules.VsockAddressFamily, StreamType | CloseOnExecuteFlag, 0);

        if (result < 0)
        {
            throw new SocketException((int)SocketErrorOf(-result));
        }

        var handle = new SafeSocketHandle(result, ownsHandle: true);

        try
        {
            return wrapHandle(handle);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Names a <c>socket(2)</c> <c>errno</c> as a <see cref="SocketError"/>.
    /// </summary>
    /// <param name="errno">The Linux error number.</param>
    /// <returns>The matching error, or <see cref="SocketError.SocketError"/> for one not named here.</returns>
    internal static SocketError SocketErrorOf(int errno) => errno switch
    {
        ProtocolFamilyNotSupportedErrno => SocketError.AddressFamilyNotSupported,
        ProtocolNotSupportedErrno => SocketError.ProtocolNotSupported,
        AccessDeniedErrno => SocketError.AccessDenied,
        TooManyOpenFilesErrno or TooManyOpenFilesInSystemErrno => SocketError.TooManyOpenSockets,
        NoBufferSpaceErrno or OutOfMemoryErrno => SocketError.NoBufferSpaceAvailable,
        _ => SocketError.SocketError,
    };
}
