using System.Globalization;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>The two timestamp syntaxes: RFC 5424 section 6.2.3's and RFC 3164 section 4.1.2's.</summary>
internal static class SyslogTimestamps
{
    // "yyyy-MM-ddTHH:mm:ss", where '0' stands for any digit.
    private const string DateAndTimeShape = "0000-00-00T00:00:00";
    private const int MostFractionDigits = 6;

    private static readonly string[] MonthNames =
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>Whether <paramref name="text"/> is a whole RFC 5424 <c>FULL-DATE "T" FULL-TIME</c>.</summary>
    public static bool IsRfc5424(ReadOnlySpan<char> text) =>
        Matches(text, DateAndTimeShape)
        && IsDate(text)
        && IsHourAndMinute(text[11..])
        && IsAtMost(text[17..19], 59)
        && IsZone(SkipFraction(text[DateAndTimeShape.Length..]));

    /// <summary>Whether <paramref name="text"/> starts with BSD format's <c>Mmm dd hh:mm:ss</c> and a space.</summary>
    public static bool StartsWithBsd(ReadOnlySpan<char> text) =>
        text.Length > 15
        && Array.IndexOf(MonthNames, text[..3].ToString()) >= 0
        && text[3] == ' '
        && IsBsdDay(text[4..6])
        && Matches(text[6..], " 00:00:00 ")
        && IsHourAndMinute(text[7..])
        && IsAtMost(text[13..15], 59);

    private static bool Matches(ReadOnlySpan<char> text, string shape)
    {
        if (text.Length < shape.Length)
        {
            return false;
        }

        for (var index = 0; index < shape.Length; index++)
        {
            var fits = shape[index] == '0' ? char.IsAsciiDigit(text[index]) : text[index] == shape[index];
            if (!fits)
            {
                return false;
            }
        }

        return true;
    }

    // Every caller has already checked that these characters are digits.
    private static int Number(ReadOnlySpan<char> digits) =>
        int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    private static bool IsAtMost(ReadOnlySpan<char> digits, int most) => Number(digits) <= most;

    private static bool IsDate(ReadOnlySpan<char> text)
    {
        var year = Number(text[..4]);
        var month = Number(text[5..7]);
        var day = Number(text[8..10]);

        // Year 0000 is 4DIGIT too and is a leap year, as 2000 is; DateTime starts at year 1.
        return month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year == 0 ? 2000 : year, month);
    }

    // "HH:mm" at the start of text, already shaped.
    private static bool IsHourAndMinute(ReadOnlySpan<char> text) => IsAtMost(text[..2], 23) && IsAtMost(text[3..5], 59);

    // What follows TIME-SECFRAC, when there is a valid one; a bad one is left to fail as a zone.
    private static ReadOnlySpan<char> SkipFraction(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || text[0] != '.')
        {
            return text;
        }

        var digits = text[1..].IndexOfAnyExceptInRange('0', '9');
        return digits is >= 1 and <= MostFractionDigits ? text[(digits + 1)..] : text;
    }

    private static bool IsZone(ReadOnlySpan<char> text) =>
        text is "Z"
        || (text.Length == 6 && text[0] is '+' or '-' && Matches(text[1..], "00:00") && IsHourAndMinute(text[1..]));

    // 10 to 31 as written; below 10 a space and the digit.
    private static bool IsBsdDay(ReadOnlySpan<char> day) =>
        day[0] == ' '
            ? day[1] is >= '1' and <= '9'
            : day[0] is >= '1' and <= '3' && char.IsAsciiDigit(day[1]) && IsAtMost(day, 31);
}
