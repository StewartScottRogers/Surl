using Surl.Content;

namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>SSH_FXP_EXTENDED</c>: <c>statvfs@openssh.com</c> and <c>fstatvfs@openssh.com</c> are answered
/// with ADR-0241's figures, which say nothing about the host, and every other extension is
/// <c>OP_UNSUPPORTED</c>.
/// </summary>
internal sealed partial class SftpSession
{
    // An answer is not noted (ADR-0241 decision 6).
    private byte[] AnswerExtended(SftpRequest request)
    {
        var name = Render(request.ReadString());

        return name switch
        {
            SftpReply.StatvfsExtension => AnswerStatvfs(request),
            SftpReply.FstatvfsExtension => AnswerHandleStatvfs(request),
            _ => Refuse(request, name, SftpStatusCode.OperationUnsupported, "Extension not supported"),
        };
    }

    // ADR-0241 decision 1: the path is looked up as STAT looks it up.
    private byte[] AnswerStatvfs(SftpRequest request)
    {
        var path = request.ReadString();
        request.RequireEnd();
        var mapping = Map(path, out _);

        return mapping is null || StatusAt(mapping) is null
            ? Absent(request, $"{SftpReply.StatvfsExtension} {Render(path)}")
            : StatisticsAt(request, mapping);
    }

    // ADR-0241 decision 1: the handle is looked up as FSTAT looks it up, so an upload not yet
    // committed is there, and a discarded one answers as it was discarded.
    private byte[] AnswerHandleStatvfs(SftpRequest request)
    {
        var handleBytes = request.ReadString();
        request.RequireEnd();
        if (FindHandle(handleBytes) is not { Handle: { Discarded: null } handle })
        {
            return RefusalForHandle(request, handleBytes);
        }

        return handle.Upload is null && StatusAt(handle.Mapping) is null
            ? Absent(request, $"{SftpReply.FstatvfsExtension} {RenderPath(handle.Path)}")
            : StatisticsAt(request, handle.Mapping);
    }

    // Only the read-only bit depends on anything, and that on configuration alone.
    private byte[] StatisticsAt(SftpRequest request, ContentPathMapping mapping) =>
        SftpReply.FileSystemStatistics(request.Id, isReadOnly: !store.PermitsWrites(mapping));
}
