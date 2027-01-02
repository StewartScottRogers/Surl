using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>The lines the front door writes to the host itself: its off-line answers and its newer-revision note.</summary>
internal static class FrontDoorAnswers
{
    /// <summary>Answers a request while <c>surl-mcp</c> is off line.</summary>
    /// <param name="request">The request; it has an <c>id</c> and a <c>method</c>.</param>
    /// <param name="notice">What is off, why, and what to do about it.</param>
    /// <returns>The response line, its <c>\n</c> included.</returns>
    public static byte[] WriteOffLine(FrontDoorMessage request, string notice) =>
        request.Method switch
        {
            "initialize" => WriteResponse(request.Id!, writer => WriteInitializeResult(writer, request.ProtocolVersion, notice)),
            "ping" => WriteResponse(request.Id!, WriteEmptyResult),
            "tools/list" => WriteResponse(request.Id!, WriteNoToolsResult),
            "tools/call" => WriteResponse(request.Id!, writer => WriteToolResult(writer, notice)),
            _ => WriteResponse(request.Id!, writer => WriteError(writer, notice)),
        };

    /// <summary>Gets the note for a client that asks for a revision newer than any <c>surl-mcp</c> knows.</summary>
    /// <param name="requested">The revision the client asked for, or <see langword="null"/> when it asked for none.</param>
    /// <returns>The note, or <see langword="null"/> when the revision is not newer.</returns>
    public static string? FindNewerRevisionNote(string? requested) =>
        string.CompareOrdinal(requested, McpProtocolVersions.Latest) > 0
            ? $"surl-mcp: your MCP client asked for protocol revision {requested}, newer than surl-mcp knows; "
                + $"surl-mcp answers {McpProtocolVersions.Latest}, which it has not tested with your client."
            : null;

    /// <summary>Adds <paramref name="note"/> to the <c>instructions</c> of an <c>initialize</c> response.</summary>
    /// <param name="response">The real tool's response line.</param>
    /// <param name="note">The note.</param>
    /// <returns>The response with the note, or unchanged when it carries no result.</returns>
    public static byte[] AddInstructionsNote(byte[] response, string note)
    {
        var message = JsonNode.Parse(response)!.AsObject();
        if (message["result"] is not JsonObject result)
        {
            return response;
        }

        result["instructions"] = JsonValue.Create($"{(string?)result["instructions"]} {note}".TrimStart());
        return Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
    }

    private static byte[] WriteResponse(string id, Action<Utf8JsonWriter> writeOutcome)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WritePropertyName("id");
            writer.WriteRawValue(id);
            writeOutcome(writer);
            writer.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteInitializeResult(Utf8JsonWriter writer, string? requested, string notice)
    {
        writer.WriteStartObject("result");
        writer.WriteString("protocolVersion", McpProtocolVersions.Negotiate(requested ?? McpProtocolVersions.Latest));
        writer.WriteStartObject("capabilities");
        writer.WriteStartObject("tools");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteStartObject("serverInfo");
        writer.WriteString("name", Program.ServerName);
        writer.WriteString("version", SurlMcpHelpText.Version);
        writer.WriteEndObject();
        writer.WriteString("instructions", notice);
        writer.WriteEndObject();
    }

    private static void WriteEmptyResult(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("result");
        writer.WriteEndObject();
    }

    private static void WriteNoToolsResult(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("result");
        writer.WriteStartArray("tools");
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteToolResult(Utf8JsonWriter writer, string notice)
    {
        writer.WriteStartObject("result");
        writer.WriteStartArray("content");
        writer.WriteStartObject();
        writer.WriteString("type", "text");
        writer.WriteString("text", notice);
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteBoolean("isError", true);
        writer.WriteEndObject();
    }

    private static void WriteError(Utf8JsonWriter writer, string notice)
    {
        writer.WriteStartObject("error");
        writer.WriteNumber("code", JsonRpcErrorCodes.InternalError);
        writer.WriteString("message", notice);
        writer.WriteEndObject();
    }
}
