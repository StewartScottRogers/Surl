namespace Surl.Extended.Protocol.Syslog;

/// <summary>How one syslog message was read (ADR-0232 decision 6).</summary>
public enum SyslogMessageFormat
{
    /// <summary>RFC 5424: a priority, then <c>1 </c> and its header and structured data.</summary>
    Rfc5424,

    /// <summary>The older BSD format of RFC 3164: any other valid priority.</summary>
    Bsd,

    /// <summary>Neither: the bytes are kept, with the reason.</summary>
    Malformed,
}
