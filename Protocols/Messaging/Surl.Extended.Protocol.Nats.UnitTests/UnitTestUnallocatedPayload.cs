using System.Buffers;
using System.Runtime.InteropServices;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// A payload that reports a length far past what it holds, so a test can offer a delivery too large
/// for one array without allocating it. Only its length may be used: its bytes are never to be read.
/// </summary>
internal sealed class UnitTestUnallocatedPayload(int reportedLength) : MemoryManager<byte>
{
    private byte onlyByte;

    public override Memory<byte> Memory => CreateMemory(reportedLength);

    public override Span<byte> GetSpan() => MemoryMarshal.CreateSpan(ref onlyByte, reportedLength);

    public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

    public override void Unpin() => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
    }
}
