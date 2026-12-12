using System.Security.Cryptography;
using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

/// <summary>The identifier source a <see cref="WebDavState"/> uses when its host gives none: the operating system's.</summary>
internal sealed class SystemIdentifierRandom : IIdentifierRandom
{
    public void NextBytes(Span<byte> destination) => RandomNumberGenerator.Fill(destination);
}
