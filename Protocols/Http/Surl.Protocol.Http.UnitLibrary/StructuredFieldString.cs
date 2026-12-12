using System.Text;

namespace Surl.Protocol.Http;

/// <summary>Reads an RFC 8941 section 3.3.3 String: quoted printable ASCII in which a backslash escapes a quote or a backslash.</summary>
internal static class StructuredFieldString
{
    /// <summary>Reads <paramref name="field"/> as one whole String.</summary>
    /// <param name="field">The field value, trimmed.</param>
    /// <param name="text">The String's characters when it is well formed; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the value is exactly one well-formed String.</returns>
    internal static bool TryRead(string field, out string? text)
    {
        text = null;
        if (field.Length < 2 || field[0] != '"' || field[^1] != '"')
        {
            return false;
        }

        var characters = new StringBuilder();
        var index = 1;
        while (index < field.Length - 1)
        {
            if (!TryReadCharacter(field, ref index, out var character))
            {
                return false;
            }

            characters.Append(character);
        }

        text = characters.ToString();

        return true;
    }

    private static bool TryReadCharacter(string field, ref int index, out char character)
    {
        character = field[index++];
        if (character != '\\')
        {
            return character is >= ' ' and <= '~' and not '"';
        }

        character = index < field.Length - 1 ? field[index++] : '\0';

        return character is '"' or '\\';
    }
}
