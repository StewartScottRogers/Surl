namespace Surl.ObliviousHttp.UnitTests;

/// <summary>
/// The hexadecimal figures of RFC 9292 section 5, pasted from the RFC text (rfc9292.txt, lines 496-504, 521-529, 570-592 and
/// 621-623) with their three-space indent removed; the text column to the right of each dump is ignored when read.
/// </summary>
internal static class Rfc9292Figures
{
    /// <summary>Figure 8: known-length binary encoding of the request.</summary>
    public const string Figure8KnownLengthRequest = """
00034745 54056874 74707300 0a2f6865  ..GET.https../he
6c6c6f2e 74787440 6c0a7573 65722d61  llo.txt@l.user-a
67656e74 34637572 6c2f372e 31362e33  gent4curl/7.16.3
206c6962 6375726c 2f372e31 362e3320   libcurl/7.16.3
4f70656e 53534c2f 302e392e 376c207a  OpenSSL/0.9.7l z
6c69622f 312e322e 3304686f 73740f77  lib/1.2.3.host.w
77772e65 78616d70 6c652e63 6f6d0f61  ww.example.com.a
63636570 742d6c61 6e677561 67650665  ccept-language.e
6e2c206d 690000                      n, mi..
""";

    /// <summary>Figure 9: indeterminate-length binary encoding of the request, with 10 bytes of padding.</summary>
    public const string Figure9IndeterminateLengthRequest = """
02034745 54056874 74707300 0a2f6865  ..GET.https../he
6c6c6f2e 7478740a 75736572 2d616765  llo.txt.user-age
6e743463 75726c2f 372e3136 2e33206c  nt4curl/7.16.3 l
69626375 726c2f37 2e31362e 33204f70  ibcurl/7.16.3 Op
656e5353 4c2f302e 392e376c 207a6c69  enSSL/0.9.7l zli
622f312e 322e3304 686f7374 0f777777  b/1.2.3.host.www
2e657861 6d706c65 2e636f6d 0f616363  .example.com.acc
6570742d 6c616e67 75616765 06656e2c  ept-language.en,
206d6900 00000000 00000000 00000000   mi.............
""";

    /// <summary>Figure 11: binary response, including informational responses 102 and 103 (indeterminate length).</summary>
    public const string Figure11IndeterminateLengthResponse = """
03406607 72756e6e 696e670a 22736c65  .@f.running."sle
65702031 35220040 67046c69 6e6b233c  ep 15".@g.link#<
2f737479 6c652e63 73733e3b 2072656c  /style.css>; rel
3d707265 6c6f6164 3b206173 3d737479  =preload; as=sty
6c65046c 696e6b24 3c2f7363 72697074  le.link$</script
2e6a733e 3b207265 6c3d7072 656c6f61  .js>; rel=preloa
643b2061 733d7363 72697074 0040c804  d; as=script.@..
64617465 1d4d6f6e 2c203237 204a756c  date.Mon, 27 Jul
20323030 39203132 3a32383a 35332047   2009 12:28:53 G
4d540673 65727665 72064170 61636865  MT.server.Apache
0d6c6173 742d6d6f 64696669 65641d57  .last-modified.W
65642c20 3232204a 756c2032 30303920  ed, 22 Jul 2009
31393a31 353a3536 20474d54 04657461  19:15:56 GMT.eta
67142233 34616133 38372d64 2d313536  g."34aa387-d-156
38656230 30220d61 63636570 742d7261  8eb00".accept-ra
6e676573 05627974 65730e63 6f6e7465  nges.bytes.conte
6e742d6c 656e6774 68023531 04766172  nt-length.51.var
790f4163 63657074 2d456e63 6f64696e  y.Accept-Encodin
670c636f 6e74656e 742d7479 70650a74  g.content-type.t
6578742f 706c6169 6e003348 656c6c6f  ext/plain.3Hello
20576f72 6c642120 4d792063 6f6e7465   World! My conte
6e742069 6e636c75 64657320 61207472  nt includes a tr
61696c69 6e672043 524c462e 0d0a0000  ailing CRLF.....
""";

    /// <summary>Figure 13: known-length encoding of the chunked response.</summary>
    public const string Figure13KnownLengthResponse = """
0140c800 1d546869 7320636f 6e74656e  .@...This conten
7420636f 6e746169 6e732043 524c462e  t contains CRLF.
0d0a0d07 74726169 6c657204 74657874  ....trailer.text
""";

    /// <summary>The bytes a figure's hexadecimal columns spell.</summary>
    public static byte[] Bytes(string figure)
    {
        var hex = new System.Text.StringBuilder();
        foreach (var line in figure.Split('\n'))
        {
            var dump = line.TrimStart();
            var textColumn = dump.IndexOf("  ", StringComparison.Ordinal);
            hex.Append((textColumn < 0 ? dump : dump[..textColumn]).Replace(" ", string.Empty));
        }

        return Convert.FromHexString(hex.ToString());
    }
}
