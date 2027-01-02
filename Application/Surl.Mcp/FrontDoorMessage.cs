using System.Text.Json;

namespace Surl.Mcp;

/// <summary>What the front door needs to know of one JSON-RPC line that passes it.</summary>
/// <param name="Id">The <c>id</c> as its JSON text, or <see langword="null"/> when there is none.</param>
/// <param name="Method">The <c>method</c>, or <see langword="null"/> when there is none.</param>
/// <param name="ProtocolVersion">The <c>params.protocolVersion</c> of an <c>initialize</c>, else <see langword="null"/>.</param>
/// <param name="Client">The client's name and version from an <c>initialize</c>'s <c>params.clientInfo</c>, else empty.</param>
internal sealed record FrontDoorMessage(string? Id, string? Method, string? ProtocolVersion, string Client)
{
    /// <summary>Reads a line.</summary>
    /// <param name="line">The line's bytes.</param>
    /// <returns>The message, or <see langword="null"/> when the line is not a JSON object.</returns>
    public static FrontDoorMessage? Read(ReadOnlyMemory<byte> line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object ? ReadObject(root) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static FrontDoorMessage ReadObject(JsonElement root)
    {
        string? id = root.TryGetProperty("id", out var idElement) ? idElement.GetRawText() : null;
        string? method = ReadString(root, "method");
        var parameters = method == "initialize" ? ReadMember(root, "params") : default;
        var client = ReadMember(parameters, "clientInfo");
        return new FrontDoorMessage(
            id,
            method,
            ReadString(parameters, "protocolVersion"),
            $"{ReadString(client, "name")} {ReadString(client, "version")}".Trim());
    }

    // A default element (ValueKind Undefined) stands for a member that is not there.
    private static JsonElement ReadMember(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var member) ? member : default;

    private static string? ReadString(JsonElement element, string name)
    {
        var member = ReadMember(element, name);
        return member.ValueKind == JsonValueKind.String ? member.GetString() : null;
    }
}
