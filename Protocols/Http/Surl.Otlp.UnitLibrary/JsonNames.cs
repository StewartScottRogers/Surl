using System.Text;

namespace Surl.Otlp;

/// <summary>OTLP's JSON mapping accepts lowerCamelCase and the original snake_case field names; both are read as camelCase.</summary>
internal static class JsonNames
{
    public static string ToCamel(string name)
    {
        if (!name.Contains('_', StringComparison.Ordinal))
        {
            return name;
        }

        var camel = new StringBuilder(name.Length);
        var upperNext = false;
        foreach (var letter in name)
        {
            if (letter == '_')
            {
                upperNext = true;
                continue;
            }

            camel.Append(upperNext ? char.ToUpperInvariant(letter) : letter);
            upperNext = false;
        }

        return camel.ToString();
    }
}
