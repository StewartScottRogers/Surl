namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// How a gRPC-Web request asks to be answered (PROTOCOL-WEB "Content-Type" and "Text-encoded (response)
/// streams"; ADR-0116 amendment 2, decisions 10 and 12): whether its body is base64 text, whether the
/// reply is, whether the codec is the one served (<c>+proto</c>, or none), and the reply's <c>content-type</c>.
/// </summary>
internal sealed record GrpcWebProfile
{
    private const string BinaryType = "application/grpc-web";
    private const string TextType = "application/grpc-web-text";
    private const string ProtoFormat = "+proto";

    private GrpcWebProfile()
    {
    }

    /// <summary>Whether the request's body is base64 text (<c>application/grpc-web-text</c>).</summary>
    public bool IsRequestText { get; private init; }

    /// <summary>Whether the reply is base64 text.</summary>
    public bool IsReplyText { get; private init; }

    /// <summary>Whether the message format is the one served: none (the default <c>+proto</c>) or <c>+proto</c>.</summary>
    public bool IsServed { get; private init; }

    /// <summary>The reply's <c>content-type</c>: the reply's type, with <c>+proto</c> when the request named it.</summary>
    public string ReplyContentType { get; private init; } = BinaryType;

    /// <summary>
    /// Reads a request's <c>content-type</c> and <c>accept</c>.
    /// </summary>
    /// <param name="mediaType">The <c>content-type</c> without its parameters.</param>
    /// <param name="accept">The request's first <c>accept</c> field, or <see langword="null" /> when it has none.</param>
    /// <returns>The profile, or <see langword="null" /> when the request is not gRPC-Web.</returns>
    public static GrpcWebProfile? Read(string mediaType, string? accept)
    {
        var lower = mediaType.ToLowerInvariant();
        var isText = TryReadFormat(lower, TextType, out var format);
        if (!isText && !TryReadFormat(lower, BinaryType, out format))
        {
            return null;
        }

        var isReplyText = IsReplyTextFor(accept, isText);
        return new GrpcWebProfile
        {
            IsRequestText = isText,
            IsReplyText = isReplyText,
            IsServed = format.Length == 0 || format == ProtoFormat,
            ReplyContentType = (isReplyText ? TextType : BinaryType) + (format == ProtoFormat ? ProtoFormat : string.Empty),
        };
    }

    // The reply is text when Accept names the text type, binary when it names only the binary type,
    // and otherwise follows the request's own content-type.
    private static bool IsReplyTextFor(string? accept, bool isRequestText)
    {
        var accepted = (accept ?? string.Empty).Split(',').Select(entry => entry.Split(';', 2)[0].Trim().ToLowerInvariant()).ToList();
        if (accepted.Any(entry => TryReadFormat(entry, TextType, out _)))
        {
            return true;
        }

        return !accepted.Any(entry => TryReadFormat(entry, BinaryType, out _)) && isRequestText;
    }

    // True when mediaType is type itself or type followed by "+format"; format is the "+format" part or empty.
    private static bool TryReadFormat(string mediaType, string type, out string format)
    {
        format = string.Empty;
        if (!mediaType.StartsWith(type, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = mediaType[type.Length..];
        if (rest.Length > 0 && rest[0] != '+')
        {
            return false;
        }

        format = rest;
        return true;
    }
}
