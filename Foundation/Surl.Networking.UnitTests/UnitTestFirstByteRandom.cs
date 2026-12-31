using System.Security.Cryptography;

namespace Surl.Networking;

/// <summary>
/// A deterministic random source: every draw is filled with the number of the draw, except a one-byte draw, which is
/// <paramref name="oneByte"/> - so a generated ECH key has the <c>config_id</c> the test names.
/// </summary>
internal sealed class UnitTestFirstByteRandom(byte oneByte) : RandomNumberGenerator
{
    private byte draws;

    public override void GetBytes(byte[] data) => Array.Fill(data, data.Length == 1 ? oneByte : (byte)(oneByte + ++draws));
}
