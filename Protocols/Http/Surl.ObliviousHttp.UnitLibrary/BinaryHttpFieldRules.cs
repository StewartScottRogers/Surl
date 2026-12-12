namespace Surl.ObliviousHttp;

/// <summary>What RFC 9292 section 3.4 and 3.6 make invalid in control data and field lines, shared by the reader and the writer.</summary>
internal static class BinaryHttpFieldRules
{
    public static BinaryHttpMalformation ValidateField(BinaryHttpField field, bool pseudoFieldsAllowed, ref bool ordinaryFieldSeen)
    {
        var name = field.Name;
        if (name.Length == 0)
        {
            return BinaryHttpMalformation.EmptyFieldName;
        }

        var isPseudoField = name[0] == ':';
        if (isPseudoField)
        {
            if (!pseudoFieldsAllowed || name is ":method" or ":scheme" or ":authority" or ":path" or ":status")
            {
                return BinaryHttpMalformation.ForbiddenPseudoField;
            }

            if (ordinaryFieldSeen)
            {
                return BinaryHttpMalformation.MisplacedPseudoField;
            }
        }
        else
        {
            ordinaryFieldSeen = true;
        }

        var token = isPseudoField ? name[1..] : name;
        if (!IsToken(token) || token.Any(char.IsAsciiLetterUpper))
        {
            return BinaryHttpMalformation.InvalidFieldName;
        }

        return IsValidValue(field.Value) ? BinaryHttpMalformation.None : BinaryHttpMalformation.InvalidFieldValue;
    }

    public static BinaryHttpMalformation ValidateRequestControlData(string method, string scheme)
    {
        return IsToken(method) && IsToken(scheme) ? BinaryHttpMalformation.None : BinaryHttpMalformation.InvalidRequestControlData;
    }

    private static bool IsToken(string text)
    {
        return text.Length > 0 && text.All(IsTokenCharacter);
    }

    private static bool IsTokenCharacter(char character)
    {
        return char.IsAsciiLetterOrDigit(character) || "!#$%&'*+-.^_`|~".Contains(character);
    }

    private static bool IsValidValue(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }

        return value.IndexOfAny(['\0', '\r', '\n']) < 0 && value[0] is not (' ' or '\t') && value[^1] is not (' ' or '\t');
    }
}
