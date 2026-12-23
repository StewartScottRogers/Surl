namespace Surl.Extended.Protocol.Amqp0;

/// <summary>One item of a connection's ordered outbound queue.</summary>
/// <param name="Bytes">What to write; none only runs <paramref name="Written"/> in its turn.</param>
/// <param name="Written">Run by the writer once the connection has taken the bytes, before it writes
/// anything more; never run for bytes dropped or not written. One with no bytes can hold the writer,
/// as the one ahead of a channel frame's answer does until the frame's changes are saved.</param>
internal readonly record struct Amqp0OutgoingWrite(byte[] Bytes, Func<ValueTask>? Written = null);
