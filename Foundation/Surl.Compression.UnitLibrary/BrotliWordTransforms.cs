namespace Surl.Compression;

/// <summary>The 121 word transformations of RFC 7932 appendix B, each a prefix, an elementary transform and a suffix.</summary>
internal static class BrotliWordTransforms
{
    /// <summary>How many transformations there are; a transform ID of this or more is refused.</summary>
    public const int Count = 121;

    /// <summary>The transformations by transform ID, as the RFC's appendix B lists them.</summary>
    public static readonly BrotliWordTransform[] All =
    [
        Transform("", BrotliTransformKind.Identity, 0, ""),  // 0
        Transform("", BrotliTransformKind.Identity, 0, " "),  // 1
        Transform(" ", BrotliTransformKind.Identity, 0, " "),  // 2
        Transform("", BrotliTransformKind.OmitFirst, 1, ""),  // 3
        Transform("", BrotliTransformKind.FermentFirst, 0, " "),  // 4
        Transform("", BrotliTransformKind.Identity, 0, " the "),  // 5
        Transform(" ", BrotliTransformKind.Identity, 0, ""),  // 6
        Transform("s ", BrotliTransformKind.Identity, 0, " "),  // 7
        Transform("", BrotliTransformKind.Identity, 0, " of "),  // 8
        Transform("", BrotliTransformKind.FermentFirst, 0, ""),  // 9
        Transform("", BrotliTransformKind.Identity, 0, " and "),  // 10
        Transform("", BrotliTransformKind.OmitFirst, 2, ""),  // 11
        Transform("", BrotliTransformKind.OmitLast, 1, ""),  // 12
        Transform(", ", BrotliTransformKind.Identity, 0, " "),  // 13
        Transform("", BrotliTransformKind.Identity, 0, ", "),  // 14
        Transform(" ", BrotliTransformKind.FermentFirst, 0, " "),  // 15
        Transform("", BrotliTransformKind.Identity, 0, " in "),  // 16
        Transform("", BrotliTransformKind.Identity, 0, " to "),  // 17
        Transform("e ", BrotliTransformKind.Identity, 0, " "),  // 18
        Transform("", BrotliTransformKind.Identity, 0, "\""),  // 19
        Transform("", BrotliTransformKind.Identity, 0, "."),  // 20
        Transform("", BrotliTransformKind.Identity, 0, "\">"),  // 21
        Transform("", BrotliTransformKind.Identity, 0, "\n"),  // 22
        Transform("", BrotliTransformKind.OmitLast, 3, ""),  // 23
        Transform("", BrotliTransformKind.Identity, 0, "]"),  // 24
        Transform("", BrotliTransformKind.Identity, 0, " for "),  // 25
        Transform("", BrotliTransformKind.OmitFirst, 3, ""),  // 26
        Transform("", BrotliTransformKind.OmitLast, 2, ""),  // 27
        Transform("", BrotliTransformKind.Identity, 0, " a "),  // 28
        Transform("", BrotliTransformKind.Identity, 0, " that "),  // 29
        Transform(" ", BrotliTransformKind.FermentFirst, 0, ""),  // 30
        Transform("", BrotliTransformKind.Identity, 0, ". "),  // 31
        Transform(".", BrotliTransformKind.Identity, 0, ""),  // 32
        Transform(" ", BrotliTransformKind.Identity, 0, ", "),  // 33
        Transform("", BrotliTransformKind.OmitFirst, 4, ""),  // 34
        Transform("", BrotliTransformKind.Identity, 0, " with "),  // 35
        Transform("", BrotliTransformKind.Identity, 0, "'"),  // 36
        Transform("", BrotliTransformKind.Identity, 0, " from "),  // 37
        Transform("", BrotliTransformKind.Identity, 0, " by "),  // 38
        Transform("", BrotliTransformKind.OmitFirst, 5, ""),  // 39
        Transform("", BrotliTransformKind.OmitFirst, 6, ""),  // 40
        Transform(" the ", BrotliTransformKind.Identity, 0, ""),  // 41
        Transform("", BrotliTransformKind.OmitLast, 4, ""),  // 42
        Transform("", BrotliTransformKind.Identity, 0, ". The "),  // 43
        Transform("", BrotliTransformKind.FermentAll, 0, ""),  // 44
        Transform("", BrotliTransformKind.Identity, 0, " on "),  // 45
        Transform("", BrotliTransformKind.Identity, 0, " as "),  // 46
        Transform("", BrotliTransformKind.Identity, 0, " is "),  // 47
        Transform("", BrotliTransformKind.OmitLast, 7, ""),  // 48
        Transform("", BrotliTransformKind.OmitLast, 1, "ing "),  // 49
        Transform("", BrotliTransformKind.Identity, 0, "\n\t"),  // 50
        Transform("", BrotliTransformKind.Identity, 0, ":"),  // 51
        Transform(" ", BrotliTransformKind.Identity, 0, ". "),  // 52
        Transform("", BrotliTransformKind.Identity, 0, "ed "),  // 53
        Transform("", BrotliTransformKind.OmitFirst, 9, ""),  // 54
        Transform("", BrotliTransformKind.OmitFirst, 7, ""),  // 55
        Transform("", BrotliTransformKind.OmitLast, 6, ""),  // 56
        Transform("", BrotliTransformKind.Identity, 0, "("),  // 57
        Transform("", BrotliTransformKind.FermentFirst, 0, ", "),  // 58
        Transform("", BrotliTransformKind.OmitLast, 8, ""),  // 59
        Transform("", BrotliTransformKind.Identity, 0, " at "),  // 60
        Transform("", BrotliTransformKind.Identity, 0, "ly "),  // 61
        Transform(" the ", BrotliTransformKind.Identity, 0, " of "),  // 62
        Transform("", BrotliTransformKind.OmitLast, 5, ""),  // 63
        Transform("", BrotliTransformKind.OmitLast, 9, ""),  // 64
        Transform(" ", BrotliTransformKind.FermentFirst, 0, ", "),  // 65
        Transform("", BrotliTransformKind.FermentFirst, 0, "\""),  // 66
        Transform(".", BrotliTransformKind.Identity, 0, "("),  // 67
        Transform("", BrotliTransformKind.FermentAll, 0, " "),  // 68
        Transform("", BrotliTransformKind.FermentFirst, 0, "\">"),  // 69
        Transform("", BrotliTransformKind.Identity, 0, "=\""),  // 70
        Transform(" ", BrotliTransformKind.Identity, 0, "."),  // 71
        Transform(".com/", BrotliTransformKind.Identity, 0, ""),  // 72
        Transform(" the ", BrotliTransformKind.Identity, 0, " of the "),  // 73
        Transform("", BrotliTransformKind.FermentFirst, 0, "'"),  // 74
        Transform("", BrotliTransformKind.Identity, 0, ". This "),  // 75
        Transform("", BrotliTransformKind.Identity, 0, ","),  // 76
        Transform(".", BrotliTransformKind.Identity, 0, " "),  // 77
        Transform("", BrotliTransformKind.FermentFirst, 0, "("),  // 78
        Transform("", BrotliTransformKind.FermentFirst, 0, "."),  // 79
        Transform("", BrotliTransformKind.Identity, 0, " not "),  // 80
        Transform(" ", BrotliTransformKind.Identity, 0, "=\""),  // 81
        Transform("", BrotliTransformKind.Identity, 0, "er "),  // 82
        Transform(" ", BrotliTransformKind.FermentAll, 0, " "),  // 83
        Transform("", BrotliTransformKind.Identity, 0, "al "),  // 84
        Transform(" ", BrotliTransformKind.FermentAll, 0, ""),  // 85
        Transform("", BrotliTransformKind.Identity, 0, "='"),  // 86
        Transform("", BrotliTransformKind.FermentAll, 0, "\""),  // 87
        Transform("", BrotliTransformKind.FermentFirst, 0, ". "),  // 88
        Transform(" ", BrotliTransformKind.Identity, 0, "("),  // 89
        Transform("", BrotliTransformKind.Identity, 0, "ful "),  // 90
        Transform(" ", BrotliTransformKind.FermentFirst, 0, ". "),  // 91
        Transform("", BrotliTransformKind.Identity, 0, "ive "),  // 92
        Transform("", BrotliTransformKind.Identity, 0, "less "),  // 93
        Transform("", BrotliTransformKind.FermentAll, 0, "'"),  // 94
        Transform("", BrotliTransformKind.Identity, 0, "est "),  // 95
        Transform(" ", BrotliTransformKind.FermentFirst, 0, "."),  // 96
        Transform("", BrotliTransformKind.FermentAll, 0, "\">"),  // 97
        Transform(" ", BrotliTransformKind.Identity, 0, "='"),  // 98
        Transform("", BrotliTransformKind.FermentFirst, 0, ","),  // 99
        Transform("", BrotliTransformKind.Identity, 0, "ize "),  // 100
        Transform("", BrotliTransformKind.FermentAll, 0, "."),  // 101
        Transform("\u00c2\u00a0", BrotliTransformKind.Identity, 0, ""),  // 102
        Transform(" ", BrotliTransformKind.Identity, 0, ","),  // 103
        Transform("", BrotliTransformKind.FermentFirst, 0, "=\""),  // 104
        Transform("", BrotliTransformKind.FermentAll, 0, "=\""),  // 105
        Transform("", BrotliTransformKind.Identity, 0, "ous "),  // 106
        Transform("", BrotliTransformKind.FermentAll, 0, ", "),  // 107
        Transform("", BrotliTransformKind.FermentFirst, 0, "='"),  // 108
        Transform(" ", BrotliTransformKind.FermentFirst, 0, ","),  // 109
        Transform(" ", BrotliTransformKind.FermentAll, 0, "=\""),  // 110
        Transform(" ", BrotliTransformKind.FermentAll, 0, ", "),  // 111
        Transform("", BrotliTransformKind.FermentAll, 0, ","),  // 112
        Transform("", BrotliTransformKind.FermentAll, 0, "("),  // 113
        Transform("", BrotliTransformKind.FermentAll, 0, ". "),  // 114
        Transform(" ", BrotliTransformKind.FermentAll, 0, "."),  // 115
        Transform("", BrotliTransformKind.FermentAll, 0, "='"),  // 116
        Transform(" ", BrotliTransformKind.FermentAll, 0, ". "),  // 117
        Transform(" ", BrotliTransformKind.FermentFirst, 0, "=\""),  // 118
        Transform(" ", BrotliTransformKind.FermentAll, 0, "='"),  // 119
        Transform(" ", BrotliTransformKind.FermentFirst, 0, "='"),  // 120
    ];

    private static BrotliWordTransform Transform(string prefix, BrotliTransformKind kind, int omitted, string suffix) =>
        new(System.Text.Encoding.Latin1.GetBytes(prefix), kind, omitted, System.Text.Encoding.Latin1.GetBytes(suffix));
}
