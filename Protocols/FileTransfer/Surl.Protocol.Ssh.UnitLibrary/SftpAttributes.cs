namespace Surl.Protocol.Ssh;

/// <summary>
/// An <c>ATTRS</c> field a client sent (draft-ietf-secsh-filexfer-02, section 5), with what the
/// write side acts on: the size, the permissions, the modification time and the owners (ADR-0241,
/// decision 3). The extended pairs are read past; only their presence matters (ADR-0054, decision 10).
/// </summary>
/// <param name="Flags">The <c>flags</c> word as sent.</param>
/// <param name="Size">The <c>size</c> when <c>SIZE</c> is set.</param>
/// <param name="Permissions">The <c>permissions</c> when <c>PERMISSIONS</c> is set.</param>
/// <param name="ModificationTime">The <c>mtime</c>, in Unix seconds, when <c>ACMODTIME</c> is set.</param>
/// <param name="Owners">The <c>uid</c> and <c>gid</c> when <c>UIDGID</c> is set.</param>
internal sealed record SftpAttributes(uint Flags, ulong? Size, uint? Permissions, uint? ModificationTime, (uint OwnerId, uint GroupId)? Owners)
{
    /// <summary><c>SSH_FILEXFER_ATTR_SIZE</c>.</summary>
    public const uint SizeFlag = 0x00000001;

    /// <summary><c>SSH_FILEXFER_ATTR_UIDGID</c>.</summary>
    public const uint OwnersFlag = 0x00000002;

    /// <summary><c>SSH_FILEXFER_ATTR_PERMISSIONS</c>.</summary>
    public const uint PermissionsFlag = 0x00000004;

    /// <summary><c>SSH_FILEXFER_ATTR_ACMODTIME</c>.</summary>
    public const uint TimesFlag = 0x00000008;

    /// <summary><c>SSH_FILEXFER_ATTR_EXTENDED</c>.</summary>
    public const uint ExtendedFlag = 0x80000000;

    /// <summary>
    /// Whether the attributes ask for something the store cannot keep: an extended pair
    /// (decision 10: <c>OP_UNSUPPORTED</c> <c>Permissions and owners are not kept</c>). Permissions
    /// are kept only as the read-only mark (<see cref="MakesReadOnly"/>; BL-2363, upstream case 614).
    /// </summary>
    public bool AsksForWhatIsNotKept => (Flags & ExtendedFlag) != 0;

    /// <summary>Whether nothing but permissions is asked for.</summary>
    public bool AsksForPermissionsOnly => Flags == PermissionsFlag;

    /// <summary>Whether the permissions sent leave the owner without write access (a <c>chmod 444</c>).</summary>
    public bool MakesReadOnly => Permissions is { } mode && (mode & OwnerWriteBit) == 0;

    private const uint OwnerWriteBit = 0x80;
}
