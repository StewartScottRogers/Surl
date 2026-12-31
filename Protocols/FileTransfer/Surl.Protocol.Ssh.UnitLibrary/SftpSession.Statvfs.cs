namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>SSH_FXP_EXTENDED</c>: <c>statvfs@openssh.com</c> is answered with ADR-0241's figures, which
/// say nothing about the host, and every other extension is <c>OP_UNSUPPORTED</c>.
/// </summary>
internal sealed partial class SftpSession
{
    private const string StatvfsExtension = "statvfs@openssh.com";

    // ADR-0241 decision 1: the path is looked up as STAT looks it up; only the read-only bit
    // depends on anything, and that on configuration alone. An answer is not noted (decision 6).
    private byte[] AnswerExtended(SftpRequest request)
    {
        var name = request.ReadString();
        if (Render(name) != StatvfsExtension)
        {
            return Refuse(request, Render(name), SftpStatusCode.OperationUnsupported, "Extension not supported");
        }

        var path = request.ReadString();
        request.RequireEnd();
        var mapping = Map(path, out _);

        return mapping is null || StatusAt(mapping) is null
            ? Absent(request, $"{StatvfsExtension} {Render(path)}")
            : SftpReply.FileSystemStatistics(request.Id, isReadOnly: !store.PermitsWrites(mapping));
    }
}
