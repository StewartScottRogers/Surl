using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The virtual machine socket a listen URL listens on instead of a TCP port (ADR-0218, decisions 1,
/// 6 and 11): <c>hyperv:&lt;vm&gt;:&lt;service&gt;</c> or <c>vsock:&lt;cid&gt;:&lt;port&gt;</c>. It is pure text and
/// numbers, so it is read, validated and printed the same on every operating system; only binding
/// it is platform-specific.
/// </summary>
public sealed record VmSocketAddress
{
    /// <summary>
    /// The context id that stands for the hypervisor itself, which cannot be listened on (<c>VMADDR_CID_HYPERVISOR</c>).
    /// </summary>
    public const uint HypervisorCid = 0;

    /// <summary>
    /// The context id of this partition, a loopback (<c>VMADDR_CID_LOCAL</c>; <c>local</c> in the grammar).
    /// </summary>
    public const uint LocalCid = 1;

    /// <summary>
    /// The context id of the host (<c>VMADDR_CID_HOST</c>; <c>host</c> in the grammar).
    /// </summary>
    public const uint HostCid = 2;

    /// <summary>
    /// The context id that binds every local address (<c>VMADDR_CID_ANY</c>, -1U; <c>any</c> in the grammar).
    /// </summary>
    public const uint AnyCid = uint.MaxValue;

    /// <summary>
    /// The port that lets the kernel pick one (<c>VMADDR_PORT_ANY</c>, -1U; <c>*</c> in the grammar).
    /// </summary>
    public const uint AnyPort = uint.MaxValue;

    /// <summary>
    /// The VM id that accepts connections from every partition (<c>HV_GUID_ZERO</c> and <c>HV_GUID_WILDCARD</c>; <c>any</c>).
    /// </summary>
    public static readonly Guid AnyVmId = Guid.Empty;

    /// <summary>
    /// The VM id that accepts connections from this partition's children (<c>HV_GUID_CHILDREN</c>; <c>children</c>).
    /// </summary>
    public static readonly Guid ChildrenVmId = new("90db8b89-0d35-4f79-8ce9-49ea0ac8b7cd");

    /// <summary>
    /// The VM id of the same partition (<c>HV_GUID_LOOPBACK</c>; <c>loopback</c>).
    /// </summary>
    public static readonly Guid LoopbackVmId = new("e0e16197-dd56-4a10-9195-5ee7a155a838");

    /// <summary>
    /// The VM id of the parent partition, a VM's host (<c>HV_GUID_PARENT</c>; <c>parent</c>).
    /// </summary>
    public static readonly Guid ParentVmId = new("a42e7cda-d03f-480c-9cc2-a4de20abb878");

    /// <summary>
    /// The Hyper-V service id a Linux guest's vsock port is reached by, with the port zero: Microsoft's
    /// template, whose first group is the port (<c>00000ac9</c> is port 2761).
    /// </summary>
    public static readonly Guid ServiceTemplateId = new("00000000-facb-11e6-bd58-64006a7986d3");

    private VmSocketAddress(VmSocketFamily family, Guid vmId, Guid serviceId, uint cid, uint port)
    {
        Family = family;
        VmId = vmId;
        ServiceId = serviceId;
        Cid = cid;
        Port = port;
    }

    /// <summary>
    /// Which kind of socket this is.
    /// </summary>
    public VmSocketFamily Family { get; }

    /// <summary>
    /// The Hyper-V VM id, or a wildcard VM id, when <see cref="Family"/> is <see cref="VmSocketFamily.HyperV"/>; <see cref="Guid.Empty"/> for a vsock.
    /// </summary>
    public Guid VmId { get; }

    /// <summary>
    /// The Hyper-V service id when <see cref="Family"/> is <see cref="VmSocketFamily.HyperV"/>; <see cref="Guid.Empty"/> for a vsock.
    /// </summary>
    public Guid ServiceId { get; }

    /// <summary>
    /// The vsock context id when <see cref="Family"/> is <see cref="VmSocketFamily.Vsock"/>; 0 for a Hyper-V socket.
    /// </summary>
    public uint Cid { get; }

    /// <summary>
    /// The vsock port, <see cref="AnyPort"/> for <c>*</c>, when <see cref="Family"/> is <see cref="VmSocketFamily.Vsock"/>; 0 for a Hyper-V socket.
    /// </summary>
    public uint Port { get; }

    /// <summary>
    /// Whether this endpoint accepts connections from every partition (<c>hyperv:any:...</c>,
    /// <c>vsock:any:...</c>), the loosening ADR-0218 decision 6 warns about.
    /// </summary>
    public bool AcceptsEveryPartition => Family == VmSocketFamily.HyperV ? VmId == AnyVmId : Cid == AnyCid;

    /// <summary>
    /// Whether this endpoint reaches only this partition (<c>hyperv:loopback:...</c>, <c>vsock:local:...</c>),
    /// which ADR-0218 decision 7 counts as loopback.
    /// </summary>
    public bool ReachesOnlyThisPartition => Family == VmSocketFamily.HyperV ? VmId == LoopbackVmId : Cid == LocalCid;

    /// <summary>
    /// Whether the vsock port is <see cref="AnyPort"/>, so the kernel picks one.
    /// </summary>
    public bool AsksForAnyPort => Family == VmSocketFamily.Vsock && Port == AnyPort;

    /// <summary>
    /// The endpoint in the option's grammar, <c>hyperv:&lt;vm&gt;:&lt;service&gt;</c> or <c>vsock:&lt;cid&gt;:&lt;port&gt;</c>,
    /// with the keywords for the well-known parts and the service in GUID form.
    /// </summary>
    public string VmSocketText => Family == VmSocketFamily.HyperV
        ? $"hyperv:{VmIdText}:{ServiceId:D}"
        : $"vsock:{CidText}:{PortText}";

    /// <summary>
    /// The endpoint in the status line's words, <c>hyperv://&lt;vm&gt;/&lt;service&gt;</c> or <c>vsock://&lt;cid&gt;:&lt;port&gt;</c>.
    /// </summary>
    public string VmSocketUrl => Family == VmSocketFamily.HyperV
        ? $"hyperv://{VmIdText}/{ServiceId:D}"
        : $"vsock://{CidText}:{PortText}";

    private string VmIdText =>
        VmId == AnyVmId ? "any"
        : VmId == ChildrenVmId ? "children"
        : VmId == ParentVmId ? "parent"
        : VmId == LoopbackVmId ? "loopback"
        : VmId.ToString("D");

    private string CidText => Cid switch
    {
        LocalCid => "local",
        HostCid => "host",
        AnyCid => "any",
        _ => Cid.ToString(CultureInfo.InvariantCulture),
    };

    private string PortText => AsksForAnyPort ? "*" : Port.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Creates a Hyper-V endpoint.
    /// </summary>
    /// <param name="vmId">A VM id or one of the wildcard VM ids.</param>
    /// <param name="serviceId">The service id.</param>
    /// <returns>The endpoint.</returns>
    public static VmSocketAddress ForHyperV(Guid vmId, Guid serviceId) =>
        new(VmSocketFamily.HyperV, vmId, serviceId, 0, 0);

    /// <summary>
    /// Creates a vsock endpoint.
    /// </summary>
    /// <param name="cid">The context id; <see cref="AnyCid"/> binds every local address.</param>
    /// <param name="port">The port; <see cref="AnyPort"/> lets the kernel pick one.</param>
    /// <returns>The endpoint.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cid"/> is <see cref="HypervisorCid"/>.</exception>
    public static VmSocketAddress ForVsock(uint cid, uint port)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(cid, HypervisorCid);

        return new VmSocketAddress(VmSocketFamily.Vsock, Guid.Empty, Guid.Empty, cid, port);
    }

    /// <summary>
    /// The Hyper-V service id a Linux guest's vsock port <paramref name="port"/> answers to: the
    /// <see cref="ServiceTemplateId"/> with <paramref name="port"/> as its first group.
    /// </summary>
    /// <param name="port">The vsock port.</param>
    /// <returns>The service id.</returns>
    public static Guid ServiceIdForPort(uint port)
    {
        Span<byte> bytes = stackalloc byte[16];
        ServiceTemplateId.TryWriteBytes(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, port);

        return new Guid(bytes);
    }

    /// <summary>
    /// Reads the vsock port out of a service id built from the template.
    /// </summary>
    /// <param name="serviceId">A Hyper-V service id.</param>
    /// <param name="port">The port in its first group, or 0 when <paramref name="serviceId"/> is not from the template.</param>
    /// <returns><see langword="true"/> when <paramref name="serviceId"/> is the template with some port.</returns>
    public static bool TryGetTemplatePort(Guid serviceId, out uint port)
    {
        Span<byte> bytes = stackalloc byte[16];
        serviceId.TryWriteBytes(bytes);
        port = BinaryPrimitives.ReadUInt32LittleEndian(bytes);

        var isTemplate = ServiceIdForPort(port) == serviceId;
        port = isTemplate ? port : 0;

        return isTemplate;
    }

    /// <summary>
    /// Reads <paramref name="text"/> as an endpoint without throwing (ADR-0218, decision 1).
    /// </summary>
    /// <param name="text">The text after <c>--vm-socket</c>.</param>
    /// <param name="address">The endpoint, or <see langword="null"/> when <paramref name="text"/> is refused.</param>
    /// <param name="refusalReason">
    /// Why it is refused, ready to follow <c>option --vm-socket: </c>, or <see langword="null"/> when it is read.
    /// </param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a valid endpoint.</returns>
    public static bool TryParse(
        string? text,
        [NotNullWhen(true)] out VmSocketAddress? address,
        [NotNullWhen(false)] out string? refusalReason)
    {
        refusalReason = Read(text, out address);

        return refusalReason is null;
    }

    private static string? Read(string? text, out VmSocketAddress? address)
    {
        address = null;
        if (string.IsNullOrEmpty(text))
        {
            return "the endpoint is empty";
        }

        var parts = text.Split(':');
        var isHyperV = string.Equals(parts[0], "hyperv", StringComparison.OrdinalIgnoreCase);
        if (!isHyperV && !string.Equals(parts[0], "vsock", StringComparison.OrdinalIgnoreCase))
        {
            return $"the family '{parts[0]}' is neither hyperv nor vsock";
        }

        if (parts.Length > 3)
        {
            return "the endpoint has more than three parts; write <family>:<first>:<second>";
        }

        if (parts.Length < 3 || parts[1].Length == 0 || parts[2].Length == 0)
        {
            return "the endpoint is missing a part; write <family>:<first>:<second>";
        }

        return isHyperV ? ReadHyperV(parts[1], parts[2], out address) : ReadVsock(parts[1], parts[2], out address);
    }

    private static string? ReadHyperV(string vm, string service, out VmSocketAddress? address)
    {
        address = null;
        var vmReason = ReadVmId(vm, out var vmId);
        if (vmReason is not null)
        {
            return vmReason;
        }

        var serviceReason = ReadServiceId(service, out var serviceId);
        address = serviceReason is null ? ForHyperV(vmId, serviceId) : null;

        return serviceReason;
    }

    private static string? ReadVmId(string text, out Guid vmId)
    {
        vmId = text.ToLowerInvariant() switch
        {
            "any" => AnyVmId,
            "children" => ChildrenVmId,
            "parent" => ParentVmId,
            "loopback" => LoopbackVmId,
            _ => Guid.Empty,
        };

        var isKeyword = text.ToLowerInvariant() is "any" or "children" or "parent" or "loopback";
        if (isKeyword || Guid.TryParseExact(text, "D", out vmId))
        {
            return null;
        }

        return $"the VM '{text}' is not a GUID, children, parent, loopback or any";
    }

    private static string? ReadServiceId(string text, out Guid serviceId)
    {
        serviceId = Guid.Empty;
        if (text == "*")
        {
            return "the service cannot be '*': a Hyper-V service id must be registered first";
        }

        if (uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            serviceId = ServiceIdForPort(port);
            return null;
        }

        return Guid.TryParseExact(text, "D", out serviceId)
            ? null
            : $"the service '{text}' is neither a GUID nor a decimal port from 0 to 4294967295";
    }

    private static string? ReadVsock(string cid, string port, out VmSocketAddress? address)
    {
        address = null;
        var cidReason = ReadCid(cid, out var cidValue);
        if (cidReason is not null)
        {
            return cidReason;
        }

        var portReason = ReadPort(port, out var portValue);
        address = portReason is null ? ForVsock(cidValue, portValue) : null;

        return portReason;
    }

    private static string? ReadCid(string text, out uint cid)
    {
        cid = text.ToLowerInvariant() switch
        {
            "local" => LocalCid,
            "host" => HostCid,
            "any" => AnyCid,
            _ => HypervisorCid,
        };

        if (cid != HypervisorCid)
        {
            return null;
        }

        if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out cid))
        {
            return $"the context id '{text}' is not local, host, any or a decimal number from 1 to 4294967295";
        }

        return cid == HypervisorCid ? "the context id cannot be 0, the hypervisor" : null;
    }

    private static string? ReadPort(string text, out uint port)
    {
        port = AnyPort;

        return text == "*" || uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port)
            ? null
            : $"the port '{text}' is neither * nor a decimal number from 0 to 4294967295";
    }
}
