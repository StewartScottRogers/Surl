using System.Net.Sockets;

namespace Surl.Networking;

/// <summary>
/// <see cref="VsockSocketFactory"/> (ADR-0218, amendment 2): how a Linux vsock socket is made when the .NET socket
/// constructor refuses the family. The descriptor call and the wrapping are injected, so every test here holds on
/// every platform; the real call is exercised by the Linux tests in <see cref="VmSocketConnectionListenerTests"/>.
/// </summary>
[TestClass]
public sealed class VsockSocketFactoryTests
{
    [TestMethod]
    public void Create_AsksForAVsockStreamWithCloseOnExecute_AndWrapsTheDescriptorItGets()
    {
        using var stand = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var asked = (-1, -1, -1);
        SafeSocketHandle? wrapped = null;

        var socket = VsockSocketFactory.Create(
            (domain, type, protocol) =>
            {
                asked = (domain, type, protocol);

                return (int)stand.SafeHandle.DangerousGetHandle();
            },
            handle =>
            {
                wrapped = handle;
                handle.SetHandleAsInvalid(); // the stand-in socket keeps its descriptor
                return stand;
            });

        Assert.AreSame(stand, socket);
        Assert.AreEqual((40, 1 | 0x80000, 0), asked);
        Assert.IsNotNull(wrapped);
    }

    [TestMethod]
    public void Create_WhenTheSocketCannotBeWrapped_ReleasesTheHandleAndRethrows()
    {
        using var stand = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        SafeSocketHandle? wrapped = null;

        Assert.ThrowsExactly<InvalidOperationException>(() => VsockSocketFactory.Create(
            (domain, type, protocol) => (int)stand.SafeHandle.DangerousGetHandle(),
            handle =>
            {
                wrapped = handle;
                handle.SetHandleAsInvalid(); // the stand-in socket keeps its descriptor
                throw new InvalidOperationException("not a socket");
            }));

        Assert.IsTrue(wrapped!.IsClosed);
    }

    [TestMethod]
    [DataRow(97, SocketError.AddressFamilyNotSupported)]
    [DataRow(93, SocketError.ProtocolNotSupported)]
    [DataRow(13, SocketError.AccessDenied)]
    [DataRow(24, SocketError.TooManyOpenSockets)]
    [DataRow(23, SocketError.TooManyOpenSockets)]
    [DataRow(105, SocketError.NoBufferSpaceAvailable)]
    [DataRow(12, SocketError.NoBufferSpaceAvailable)]
    [DataRow(5, SocketError.SocketError)]
    [DataRow(1, SocketError.SocketError)]
    [DataRow(98, SocketError.SocketError)]
    [DataRow(110, SocketError.SocketError)]
    public void Create_WhenTheCallFails_ThrowsASocketExceptionNamingTheErrno(int errno, SocketError expected)
    {
        var exception = Assert.ThrowsExactly<SocketException>(() => VsockSocketFactory.Create(
            (domain, type, protocol) => -errno, handle => throw new InvalidOperationException("never wrapped")));

        Assert.AreEqual(expected, exception.SocketErrorCode);
    }

    [TestMethod]
    public void Create_WithNoCalls_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => VsockSocketFactory.Create(null!, handle => null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => VsockSocketFactory.Create((d, t, p) => 0, null!));
    }
}
