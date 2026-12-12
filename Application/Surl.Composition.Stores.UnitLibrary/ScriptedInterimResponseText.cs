using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// The text grammar of the <c>routes</c> store's <c>interim</c> argument (ADR-0201 amendment, BL-2825): interim (1xx)
/// responses in the order sent, each a block of lines - a three-digit status, then one <c>Name: value</c> field per line -
/// with a blank line between blocks. It reads the text into the responses a route holds and writes them back the same way.
/// </summary>
internal static class ScriptedInterimResponseText
{
    private const string ArgumentName = "interim";

    /// <summary>Reads <paramref name="text"/> into interim responses; empty text is no response. A refusal never holds a value from the text.</summary>
    /// <param name="text">The argument text, with <c>\n</c> or <c>\r\n</c> line ends.</param>
    /// <returns>The responses in the order written.</returns>
    /// <exception cref="ArgumentException">The text is too long or is not the grammar; <see cref="ArgumentException.ParamName"/> is <c>interim</c>.</exception>
    internal static List<HttpInterimResponse> Read(string text)
    {
        if (text.Length > ScriptedHttpResponses.MaxInterimCharacters)
        {
            throw Refusal($"The interim holds {text.Length} characters, more than the {ScriptedHttpResponses.MaxInterimCharacters} a route holds.");
        }

        var responses = new List<HttpInterimResponse>();
        HttpStatus? status = null;
        var fields = new List<KeyValuePair<string, string>>();
        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.Length > 0 && status is null)
            {
                status = ReadStatus(line, responses.Count + 1);
            }
            else if (line.Length > 0)
            {
                fields.Add(ReadField(line, responses.Count + 1));
            }
            else if (status is not null)
            {
                responses.Add(new HttpInterimResponse(status, fields));
                status = null;
                fields = [];
            }
        }

        if (status is not null)
        {
            responses.Add(new HttpInterimResponse(status, fields));
        }

        return responses;
    }

    /// <summary>Writes <paramref name="responses"/> in the grammar <see cref="Read"/> takes, normalised.</summary>
    /// <param name="responses">The responses a route holds.</param>
    /// <returns>The text: a blank line between responses, one line feed between lines.</returns>
    internal static string Write(IReadOnlyList<HttpInterimResponse> responses) =>
        string.Join("\n\n", responses.Select(WriteResponse));

    private static string WriteResponse(HttpInterimResponse response)
    {
        var block = new StringBuilder().Append(response.Status.Code.ToString(CultureInfo.InvariantCulture));
        foreach (var field in response.Fields)
        {
            block.Append('\n').Append(field.Key).Append(": ").Append(field.Value);
        }

        return block.ToString();
    }

    private static HttpStatus ReadStatus(string line, int position)
    {
        var digits = line.Trim();
        var code = digits.Length == 3 && digits.All(char.IsAsciiDigit) ? int.Parse(digits, CultureInfo.InvariantCulture) : -1;
        return code >= 0
            ? new HttpStatus(code, ReasonPhraseOf(code))
            : throw Refusal($"Interim response {position} must begin with a three-digit status.");
    }

    private static KeyValuePair<string, string> ReadField(string line, int position)
    {
        var colon = line.IndexOf(':', StringComparison.Ordinal);
        return colon > 0
            ? new KeyValuePair<string, string>(line[..colon], line[(colon + 1)..].Trim())
            : throw Refusal($"Interim response {position} has a line that is not Name: value.");
    }

    private static string ReasonPhraseOf(int code) => code switch
    {
        100 => "Continue",
        102 => "Processing",
        103 => "Early Hints",
        104 => "Upload Resumption Supported",
        _ => "Interim",
    };

    private static ArgumentException Refusal(string message) => new(message, ArgumentName);
}
