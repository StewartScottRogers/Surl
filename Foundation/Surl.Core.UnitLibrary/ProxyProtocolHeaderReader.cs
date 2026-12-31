using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// Reads the PROXY protocol header, version 1 or 2, that a connection begins with
/// (https://www.haproxy.org/download/3.0/doc/proxy-protocol.txt; ADR-0239, decision 3), consuming
/// no byte after it: no read asks for more than the header still needs.
/// </summary>
public static class ProxyProtocolHeaderReader
{
    private const int Version1MaximumLength = 107;
    private const int Version2FixedLength = 16;
    private const int Version2MaximumBlockLength = 4096;

    private static readonly byte[] Version1Signature = "PROXY "u8.ToArray();
    private static readonly byte[] Version2Signature = "\r\n\r\n\0\r\nQUIT\n"u8.ToArray();
    private static readonly ProxyProtocolHeaderReading Missing = new(null, ProxyProtocolHeaderReading.MissingReason);
    private static readonly ProxyProtocolHeaderReading Malformed = new(null, ProxyProtocolHeaderReading.MalformedReason);

    /// <summary>
    /// Reads the header. It waits as long as the peer takes, so the caller bounds the wait with
    /// <paramref name="cancellationToken"/>.
    /// </summary>
    /// <param name="connection">The connection, nothing of which has been read yet.</param>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>The header, or why it is refused. A bad header is never an exception.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut a read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public static ValueTask<ProxyProtocolHeaderReading> ReadAsync(IConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return ReadSignatureAsync(connection, cancellationToken);
    }

    private static async ValueTask<ProxyProtocolHeaderReading> ReadSignatureAsync(
        IConnection connection, CancellationToken cancellationToken)
    {
        var first = new byte[1];
        if (await connection.ReadAsync(first, cancellationToken).ConfigureAwait(false) == 0)
        {
            return Missing;
        }

        var isVersion1 = first[0] == Version1Signature[0];
        var signature = isVersion1 ? Version1Signature : Version2Signature;
        var received = new byte[signature.Length];
        received[0] = first[0];
        var length = 1;
        while (signature.AsSpan().StartsWith(received.AsSpan(0, length)))
        {
            if (length == signature.Length)
            {
                return isVersion1
                    ? await ReadVersion1Async(connection, cancellationToken).ConfigureAwait(false)
                    : await ReadVersion2Async(connection, cancellationToken).ConfigureAwait(false);
            }

            var count = await connection.ReadAsync(received.AsMemory(length), cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return Malformed;
            }

            length += count;
        }

        return Missing;
    }

    private static async ValueTask<ProxyProtocolHeaderReading> ReadVersion1Async(
        IConnection connection, CancellationToken cancellationToken)
    {
        var line = new byte[Version1MaximumLength];
        Version1Signature.CopyTo(line, 0);
        var length = Version1Signature.Length;
        while (!line.AsSpan(0, length).EndsWith("\r\n"u8))
        {
            // Without a CR at the end, at least CR and LF are still to come; with one, at least the LF.
            var wanted = Math.Min(line[length - 1] == '\r' ? 1 : 2, line.Length - length);
            if (wanted == 0)
            {
                return Malformed;
            }

            var count = await connection.ReadAsync(line.AsMemory(length, wanted), cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return Malformed;
            }

            length += count;
        }

        var fields = line.AsSpan(Version1Signature.Length, length - Version1Signature.Length - 2);
        return ParseVersion1(Encoding.Latin1.GetString(fields).Split(' '));
    }

    private static ProxyProtocolHeaderReading ParseVersion1(string[] fields) => fields[0] switch
    {
        "UNKNOWN" => new(new ProxyProtocolHeader(1, null, null), null),
        "TCP4" => ParseVersion1Addresses(fields, ParseIpv4Address),
        "TCP6" => ParseVersion1Addresses(fields, ParseIpv6Address),
        _ => Malformed,
    };

    private static ProxyProtocolHeaderReading ParseVersion1Addresses(string[] fields, Func<string, IPAddress?> parseAddress)
    {
        if (fields.Length != 5)
        {
            return Malformed;
        }

        var source = ParseEndPoint(parseAddress(fields[1]), fields[3]);
        var destination = ParseEndPoint(parseAddress(fields[2]), fields[4]);
        return source is null || destination is null
            ? Malformed
            : new(new ProxyProtocolHeader(1, source, destination), null);
    }

    private static IPEndPoint? ParseEndPoint(IPAddress? address, string port) =>
        address is not null && IsCanonicalDecimal(port, IPEndPoint.MaxPort)
            ? new IPEndPoint(address, int.Parse(port, CultureInfo.InvariantCulture))
            : null;

    private static IPAddress? ParseIpv4Address(string text)
    {
        var numbers = text.Split('.');
        return numbers.Length == 4 && numbers.All(number => IsCanonicalDecimal(number, byte.MaxValue))
            ? IPAddress.Parse(text)
            : null;
    }

    // The character check keeps out the zones, brackets and ports IPAddress.TryParse would take.
    private static IPAddress? ParseIpv6Address(string text) =>
        text.All(character => char.IsAsciiHexDigit(character) || character is ':' or '.')
        && IPAddress.TryParse(text, out var address)
        && address.AddressFamily == AddressFamily.InterNetworkV6
            ? address
            : null;

    // Digits only, no sign and no leading zero; five digits hold the largest port.
    private static bool IsCanonicalDecimal(string text, int maximum) =>
        text.Length is > 0 and <= 5
        && text.All(char.IsAsciiDigit)
        && (text.Length == 1 || text[0] != '0')
        && int.Parse(text, CultureInfo.InvariantCulture) <= maximum;

    private static async ValueTask<ProxyProtocolHeaderReading> ReadVersion2Async(
        IConnection connection, CancellationToken cancellationToken)
    {
        var fixedPart = new byte[Version2FixedLength - Version2Signature.Length];
        if (!await FillAsync(connection, fixedPart, cancellationToken).ConfigureAwait(false))
        {
            return Malformed;
        }

        var versionAndCommand = fixedPart[0];
        var blockLength = BinaryPrimitives.ReadUInt16BigEndian(fixedPart.AsSpan(2));
        if (versionAndCommand is not (0x20 or 0x21) || blockLength > Version2MaximumBlockLength)
        {
            return Malformed;
        }

        var block = new byte[blockLength];
        if (!await FillAsync(connection, block, cancellationToken).ConfigureAwait(false))
        {
            return Malformed;
        }

        // LOCAL (0x20) ignores the family and the whole block.
        return versionAndCommand == 0x20 ? WithoutAddresses() : ParseVersion2Proxy(fixedPart[1], block);
    }

    private static ProxyProtocolHeaderReading ParseVersion2Proxy(byte familyAndProtocol, byte[] block) =>
        familyAndProtocol switch
        {
            0x11 => ParseVersion2Addresses(block, addressLength: 4),
            0x21 => ParseVersion2Addresses(block, addressLength: 16),
            0x00 or 0x12 or 0x22 or 0x31 or 0x32 => WithoutAddresses(),
            _ => Malformed,
        };

    // Source address, destination address, source port, destination port; any TLVs after them are skipped.
    private static ProxyProtocolHeaderReading ParseVersion2Addresses(byte[] block, int addressLength)
    {
        var ports = 2 * addressLength;
        if (block.Length < ports + 4)
        {
            return Malformed;
        }

        var source = new IPEndPoint(
            new IPAddress(block.AsSpan(0, addressLength)),
            BinaryPrimitives.ReadUInt16BigEndian(block.AsSpan(ports)));
        var destination = new IPEndPoint(
            new IPAddress(block.AsSpan(addressLength, addressLength)),
            BinaryPrimitives.ReadUInt16BigEndian(block.AsSpan(ports + 2)));
        return new(new ProxyProtocolHeader(2, source, destination), null);
    }

    private static ProxyProtocolHeaderReading WithoutAddresses() => new(new ProxyProtocolHeader(2, null, null), null);

    // False when the peer closes before the buffer is full.
    private static async ValueTask<bool> FillAsync(
        IConnection connection, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (!buffer.IsEmpty)
        {
            var count = await connection.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return false;
            }

            buffer = buffer[count..];
        }

        return true;
    }
}
