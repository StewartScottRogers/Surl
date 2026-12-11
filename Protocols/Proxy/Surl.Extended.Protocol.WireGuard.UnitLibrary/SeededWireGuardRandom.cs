using System.Buffers.Binary;
using System.Text;
using Surl.Cryptography.Blake2s;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// A repeatable source for <c>--wireguard-seed</c> (ADR-0219 decision 8): each label has its own stream of
/// HMAC-BLAKE2s-256 blocks over the seed, the label and a counter. A seeded key is guessable, so this is for a recording or a
/// repeatable test, never for a real client. Each <see cref="Fill"/> call uses whole blocks, so the bytes of a block it does
/// not need are skipped; the same calls in the same order still give the same bytes.
/// </summary>
public sealed class SeededWireGuardRandom : IWireGuardRandom
{
    private readonly byte[] seed = new byte[sizeof(long)];
    private readonly ulong[] counters = new ulong[Enum.GetValues<WireGuardRandomLabel>().Length];
    private readonly Lock gate = new();

    /// <summary>Starts the streams from <paramref name="seed"/>.</summary>
    public SeededWireGuardRandom(long seed) => BinaryPrimitives.WriteInt64LittleEndian(this.seed, seed);

    /// <inheritdoc />
    public void Fill(WireGuardRandomLabel label, Span<byte> destination)
    {
        byte[] labelBytes = Encoding.ASCII.GetBytes(NameOf(label));
        lock (gate)
        {
            while (!destination.IsEmpty)
            {
                byte[] input = new byte[labelBytes.Length + sizeof(ulong)];
                labelBytes.CopyTo(input, 0);
                BinaryPrimitives.WriteUInt64LittleEndian(input.AsSpan(labelBytes.Length), counters[(int)label]++);
                byte[] block = HmacBlake2s.Compute(seed, input);
                int taken = Math.Min(block.Length, destination.Length);
                block.AsSpan(0, taken).CopyTo(destination);
                destination = destination[taken..];
            }
        }
    }

    private static string NameOf(WireGuardRandomLabel label) => label switch
    {
        WireGuardRandomLabel.Static => "static",
        WireGuardRandomLabel.Ephemeral => "ephemeral",
        WireGuardRandomLabel.Index => "index",
        WireGuardRandomLabel.Cookie => "cookie",
        _ => throw new ArgumentOutOfRangeException(nameof(label), label, "Not a WireGuard random label."),
    };
}
