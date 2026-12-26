using System.Globalization;
using System.Text;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// The <c>-v</c> note about one message (ADR-0232 decision 8). It holds what the sender wrote;
/// the log escapes it, as it does every note (NFR-020).
/// </summary>
internal static class SyslogMessageLine
{
    public static string Format(SyslogMessage message)
    {
        var line = new StringBuilder("syslog message:");
        switch (message.Format)
        {
            case SyslogMessageFormat.Rfc5424:
                AppendHeader(line, "rfc5424", message);
                Append(line, "app", message.AppName);
                Append(line, "procid", message.ProcessId);
                Append(line, "msgid", message.MessageId);
                Append(line, "sd", message.StructuredData);
                break;
            case SyslogMessageFormat.Bsd:
                AppendHeader(line, "bsd", message);
                Append(line, "tag", message.AppName);
                break;
            default:
                Append(line, "format", "malformed");
                Append(line, "reason", message.MalformedReason);
                break;
        }

        Append(line, "bytes", message.Bytes.Length.ToString(CultureInfo.InvariantCulture));
        Append(line, "topic", message.Topic);
        if (message.Format != SyslogMessageFormat.Malformed)
        {
            // Last and unquoted: it runs to the end of the line.
            line.Append(" msg=").Append(message.Text is { } text ? Encoding.UTF8.GetString(text.Span) : "-");
        }

        return line.ToString();
    }

    // The fields both formats carry. The facility and severity are named as in the topic.
    private static void AppendHeader(StringBuilder line, string format, SyslogMessage message)
    {
        var levels = message.Topic.Split('/');
        Append(line, "format", format);
        Append(line, "facility", levels[1]);
        Append(line, "severity", levels[2]);
        Append(line, "time", message.Timestamp);
        Append(line, "host", message.HostName);
    }

    private static void Append(StringBuilder line, string name, string? value)
    {
        line.Append(' ').Append(name).Append('=');
        if (value is null)
        {
            line.Append('-');
        }
        else if (value.Contains(' ', StringComparison.Ordinal))
        {
            line.Append('"').Append(value).Append('"');
        }
        else
        {
            line.Append(value);
        }
    }
}
