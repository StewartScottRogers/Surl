namespace Surl.Protocol.Ssh;

/// <summary>
/// An SCP <c>C</c> or <c>D</c> line as a sink reads it: <c>C&lt;mode&gt; &lt;size&gt; &lt;name&gt;</c>
/// (ADR-0054, decision 4; ADR-0199).
/// </summary>
/// <param name="Mode">The mode's octal digits as sent; never kept, since the store has no permission model.</param>
/// <param name="Size">How many bytes of the file follow; not used on a <c>D</c> line.</param>
/// <param name="Name">The file's or directory's name, one path segment.</param>
internal sealed record ScpFileHeader(string Mode, long Size, string Name);
