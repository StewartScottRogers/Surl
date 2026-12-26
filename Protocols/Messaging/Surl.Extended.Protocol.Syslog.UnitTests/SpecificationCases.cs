namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// The messages of the shared syslog specification (version 2) cases S1 to S6, R1 to R4, R6, R7 and R9, typed from it
/// (ADR-0232; Documentation/Conformance/Extended/Syslog.md). <c>é</c> is its two UTF-8 bytes.
/// </summary>
internal static class SpecificationCases
{
    public const string S1 = "<13>1 2026-12-25T10:00:00Z web1 curl - - - hello";
    public const string S2 = "<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full";
    public const string S3 = "<13>1 2026-12-25T10:00:00Z web1 curl - - [order@32473 id=\"7\" note=\"a\\]b\"] shipped";
    public const string S4 = "<13>1 2026-12-25T10:00:00Z web1 curl - - - café";
    public const string S5First = "<13>1 2026-12-25T10:00:00Z web1 curl - - - one";
    public const string S5Second = "<13>1 2026-12-25T10:00:00Z web1 curl - - - two";
    public const string S6 = "<13>1 2026-12-25T10:00:00Z web1 curl - - -";
    public const string R1 = "<34>Oct 11 22:14:15 mymachine su: 'su root' failed for lonvick on /dev/pts/8";
    public const string R3 = "hello";
    public const string R4 = "<192>1 - - - - - -";
    public const string R6 = "hello";
    public const string R7CountStartingWithZero = "048 hello";
    public const string R7CountNotFollowedByASpace = "12x";
    public const string R9 = "<99>1 - - - - - -";
}
