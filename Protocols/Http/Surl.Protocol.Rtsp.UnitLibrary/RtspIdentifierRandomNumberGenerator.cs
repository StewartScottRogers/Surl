using System.Security.Cryptography;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Rtsp;

/// <summary>
/// A <see cref="RandomNumberGenerator"/> over an exchange's <see cref="IIdentifierRandom"/>, so a session's ID, SSRC,
/// first sequence number and first timestamp repeat under <c>--random-seed</c> (ADR-0124 decision 6, BL-2537).
/// </summary>
/// <param name="source">The exchange's <see cref="ExchangeContext.Identifiers"/>.</param>
internal sealed class RtspIdentifierRandomNumberGenerator(IIdentifierRandom source) : RandomNumberGenerator
{
    /// <inheritdoc/>
    public override void GetBytes(byte[] data) => source.NextBytes(data);
}
