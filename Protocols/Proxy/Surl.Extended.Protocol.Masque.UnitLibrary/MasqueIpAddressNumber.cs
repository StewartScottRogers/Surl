using System.Buffers.Binary;
using System.Net;

namespace Surl.Extended.Protocol.Masque;

/// <summary>An IPv4 address as the number its four bytes make, so ranges compare.</summary>
internal static class MasqueIpAddressNumber
{
    /// <summary>The number of an IPv4 address.</summary>
    /// <param name="address">An IPv4 address.</param>
    /// <returns>Its four bytes as a big-endian number.</returns>
    public static uint Of(IPAddress address) => BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    /// <summary>The number of an IPv6 address.</summary>
    /// <param name="address">An IPv6 address.</param>
    /// <returns>Its sixteen bytes as a big-endian number.</returns>
    public static UInt128 Of6(IPAddress address) => BinaryPrimitives.ReadUInt128BigEndian(address.GetAddressBytes());

    /// <summary>The sixteen bytes of an IPv6 address number.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The bytes, most significant first.</returns>
    public static byte[] Bytes6(UInt128 number)
    {
        var bytes = new byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(bytes, number);
        return bytes;
    }

    /// <summary>The four bytes of an IPv4 address number.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The bytes, most significant first.</returns>
    public static byte[] Bytes(uint number) => [(byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number];
}
