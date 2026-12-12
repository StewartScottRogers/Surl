using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Surl.Networking;

/// <summary>
/// The one call into the C library this project makes: <c>socket(2)</c>, to create an <c>AF_VSOCK</c> socket
/// descriptor the .NET socket constructor refuses to create (ADR-0218, amendment 2).
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Calls into the Linux C library; only the Linux Integration vsock tests reach it, and no fast test runs on every platform.")]
internal static partial class NativeSocketCall
{
    /// <summary>
    /// Makes an <c>AF_VSOCK</c> stream socket: the C library's descriptor, wrapped by the .NET <see cref="Socket"/>.
    /// </summary>
    /// <returns>The socket; the caller owns it.</returns>
    public static Socket CreateVsockSocket() => VsockSocketFactory.Create(Open, handle => new Socket(handle));

    /// <summary>
    /// Calls <c>socket(domain, type, protocol)</c>.
    /// </summary>
    /// <param name="domain">The address family.</param>
    /// <param name="type">The socket type and flags.</param>
    /// <param name="protocol">The protocol, 0 for the family's default.</param>
    /// <returns>The descriptor, or -1 with <see cref="Marshal.GetLastPInvokeError"/> holding <c>errno</c>.</returns>
    [LibraryImport("libc", EntryPoint = "socket", SetLastError = true)]
    private static partial int Socket(int domain, int type, int protocol);

    /// <summary>
    /// Makes a socket descriptor through the C library.
    /// </summary>
    /// <param name="domain">The address family.</param>
    /// <param name="type">The socket type and flags.</param>
    /// <param name="protocol">The protocol.</param>
    /// <returns>The descriptor, or the negated <c>errno</c> when the call failed.</returns>
    public static int Open(int domain, int type, int protocol)
    {
        try
        {
            var descriptor = Socket(domain, type, protocol);

            return descriptor >= 0 ? descriptor : -Marshal.GetLastPInvokeError();
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return -VsockSocketFactory.ProtocolFamilyNotSupportedErrno;
        }
    }
}
