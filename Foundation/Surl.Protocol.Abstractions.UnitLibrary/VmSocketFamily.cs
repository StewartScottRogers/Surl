namespace Surl.Protocol.Abstractions;

/// <summary>
/// The two kinds of virtual machine socket a listen URL can listen on (ADR-0218, decision 1).
/// </summary>
public enum VmSocketFamily
{
    /// <summary>
    /// A Hyper-V socket, <c>AF_HYPERV</c>, addressed by a VM id and a service id; bound only on Windows.
    /// </summary>
    HyperV,

    /// <summary>
    /// A virtio, VMCI or Hyper-V guest socket, <c>AF_VSOCK</c>, addressed by a context id and a port; bound only on Linux.
    /// </summary>
    Vsock,
}
