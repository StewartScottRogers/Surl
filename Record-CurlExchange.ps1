<#
.SYNOPSIS
    Records one real curl exchange against a canned loopback server, as test fixtures:
    the request bytes curl sent, its stdout, its stderr and its exit code.

.DESCRIPTION
    The request bytes upstream curl sends are the inbound fixtures Surl's tests replay,
    and they are measured from upstream curl first - never taken from the Curl port
    (ADR-0003). This script is how they are measured. It binds 127.0.0.1:<Port> with
    System.Net.Sockets.TcpListener, runs curl with the given arguments, and for each of
    the first <Connections> connections curl opens it:

      1. reads the request until the header block ends (CRLF CRLF) and, when the
         headers carry Content-Length or Transfer-Encoding: chunked, until the body has
         arrived - each read waits at most one second, so a body that never comes
         ends the read instead of hanging it;
      2. records the raw request bytes;
      3. sends that connection's canned response and closes the connection.

    It then writes four files to OutDirectory:

      request.bin   the raw request bytes, every connection's in the order accepted
      stdout.bin    curl's standard output, byte for byte
      stderr.txt    curl's standard error, byte for byte
      exitcode.txt  curl's exit code, as decimal digits with no line ending

    A connection curl never opens is not waited for: once curl exits, the listener is
    stopped. The script exits 0 when the fixtures were written, whatever curl's own
    exit code was; recording a failing curl is as useful as recording a passing one.

.PARAMETER Port
    The loopback TCP port to listen on. The URL in CurlArgs must use the same port.

.PARAMETER Response
    The canned response, as a string with backslash escapes: \r \n \t \0 \\ \" \' and
    \xHH (two hex digits). After decoding, each character becomes one byte (Latin-1),
    so a character above U+00FF is an error. The response is sent exactly as given;
    the script adds nothing. Defaults to an empty 200 with Content-Length: 0.
    Give several, one per connection, to answer a followed redirect's hops
    differently: connection N gets the Nth, and every connection past the last gets
    the last.

.PARAMETER CurlArgs
    The arguments passed to curl, one per element. Each is quoted for the Windows
    command line as needed, so an argument with spaces or quotes reaches curl intact.
    powershell -File hands a comma-separated list to the script as one string, so under
    -File a single CurlArgs string is split at its commas back into the list.
    To pass an argument that itself holds a comma, run the script from PowerShell
    (& or .\) instead. An empty element reaches curl as an empty argument (""), as
    when measuring how an option treats a blank value.

.PARAMETER OutDirectory
    Where the four fixture files are written. Created if missing; existing fixture
    files there are overwritten.

.PARAMETER Connections
    How many connections to serve. Default 1. Use more for a run that makes several
    requests, such as several URLs or a followed redirect.

.PARAMETER ResponsesPerConnection
    How many requests to read and answer on each connection before closing it. Default
    1: answer one request and close, as every mode did before this parameter. Use more
    for a handshake that must stay on one connection, such as HTTP NTLM's three legs.
    The Response values are then used in order across every request: connection C's
    request R (both counted from 0) gets Response[C * ResponsesPerConnection + R], and
    every request past the last gets the last. A connection curl closes early, or on
    which it sends nothing more within a second, is closed without waiting for the rest.
    Besides request.bin, which still holds every request in order, each request is
    written alone as request-1.bin, request-2.bin, ... when this is more than 1.
    HoldOpenMilliseconds applies after the connection's last response only.

.PARAMETER ResponseDelayMilliseconds
    How long to wait after reading each request before sending the response. Default 0.
    Use it to make a hop take a known time, as when measuring how -m counts across a
    followed redirect.

.PARAMETER Reset
    Instead of reading a request and answering it, reset each connection as soon as it
    is accepted: the socket closes with a zero linger time, so Windows sends a TCP RST
    rather than a FIN. Use it to measure what curl prints when the server resets the
    connection, as during a TLS handshake. request.bin is then empty.

.PARAMETER HoldOpenMilliseconds
    After sending each response, keep the connection open instead of closing it, until
    curl closes its end or this many milliseconds pass without a byte from curl, and
    record anything curl sends meanwhile. Default 0: close at once. Use it to measure
    what curl does with a response that stops without the peer closing, such as a head
    that never ends. The script always reports how long curl ran.

.PARAMETER RespondAfterBodyBytes
    Instead of reading the whole request, send the response as soon as the header block
    and this many body bytes have arrived, then go on reading (and recording) whatever
    curl still sends until it stops for two seconds or closes its end. Default -1: off.
    Each read then waits up to five seconds, so curl's one-second wait for
    100 Continue does not end the read early. Use it to measure a response that arrives
    while the body is being sent.

.PARAMETER InterimResponse
    An interim response, with the same backslash escapes as Response, sent on each
    connection as soon as the header block has arrived and before any body byte is
    waited for; the body is then read as usual and the canned response sent after it.
    Default empty: none. Use it to measure what curl does with a 100 Continue, e.g.
    -InterimResponse 'HTTP/1.1 100 Continue\r\n\r\n'. Ignored with RespondAfterBodyBytes.

.PARAMETER CloseUnread
    With RespondAfterBodyBytes, close the connection as soon as the response is sent,
    without reading what curl still sends: the body bytes left unread in the receive
    buffer make the close a TCP reset on Windows and Linux. Use it to measure what curl
    does with a server that closes without a lingering close.

.PARAMETER StandardInput
    What curl reads from standard input, with the same backslash escapes as Response.
    It is written in full and then standard input is closed. Default empty: standard
    input is closed at once. Use it to measure an option that reads '-', such as
    -b -.

.PARAMETER ConfigFile
    Config files to write before curl runs, for measuring curl's -K/--config reader. Each
    element is <name>=<text>: the file <name> (a bare file name, no folder) is written to
    OutDirectory with <text> decoded by the same backslash escapes as Response, one byte per
    character, and curl then runs with OutDirectory as its working directory, so CurlArgs
    and the files themselves name each other by bare name (-K a.cfg, a line config = b.cfg).
    A config file's own backslashes are therefore written \\ here. The name may not be one
    of the fixture files the script writes. Default none: curl runs in the caller's
    working directory, as before. Run the script from PowerShell (& or .\) to pass several.

.PARAMETER Ftp
    Serve one FTP session instead of HTTP responses: send a greeting, then read curl's
    commands one line at a time and answer each from a table of replies, opening a
    passive data connection for EPSV, PASV, RETR, LIST, STOR and APPE. request.bin then holds every
    command line curl sent on the control connection, and transcript.txt holds both
    directions, each line prefixed "> " (curl) or "< " (server). Response,
    Connections, ResponseDelayMilliseconds and Reset are ignored.

    The default replies are: greeting 220, USER 331, PASS 230, PWD 257 "/", EPSV 229
    with the data port, PASV 227 with 127.0.0.1 and the data port, TYPE 200, SIZE 213
    with FtpData's length, MDTM 213 20260927123456, CWD 250, REST 350 (remembering the
    offset), RETR 150 then FtpData from the last REST offset over the data connection
    then 226 (LIST, NLST and MLSD the same), STOR 150 then every byte curl sends over the data
    connection until it closes it then 226 (APPE the same), QUIT 221 (and the session
    ends), and 502 for any other command. A data connection curl closes early (a range
    read) is not an error. The bytes received on STOR's and APPE's data connections are
    written to upload.bin, and each upload adds one "= <n> bytes received on the data
    connection: <bytes>" line to transcript.txt.

    Active mode and TLS: EPRT and PORT are answered 200 and remember the address
    curl announced, and every later data connection is then dialled to that address instead
    of accepted on the passive listener. AUTH is answered 234 and the control connection is
    then served over TLS with the same throwaway certificate as -Tls (curl needs -k), with a
    "= TLS handshake completed on the control connection" line in transcript.txt; an
    overridden AUTH whose reply starts 234 is upgraded the same way. PBSZ is answered 200,
    PROT 200, and after PROT P (or with -Tls, until a PROT C or a refused PROT) every data
    connection is TLS too, ended with close_notify when the server sends. CCC is answered
    200 and, on a TLS control connection, the server then sends close_notify, reads the one
    TLS record curl answers with (its own close_notify), and serves the rest of the session
    in plaintext, with a "= TLS ended on the control connection by CCC; ..." line in
    transcript.txt saying whether that record arrived; an overridden CCC whose reply starts 2
    does the same.

.PARAMETER FtpReply
    Overrides for the FTP reply table, each 'VERB=reply' with the same backslash escapes
    as Response, e.g. 'PASS=430 Access denied'. The reply is sent as given with CRLF
    appended. VERB is a command name in capitals, GREETING for the greeting, or RETRDONE
    for the reply sent after RETR's or LIST's data, or STORDONE for the reply sent after
    STOR's or APPE's data. An overridden EPSV, PASV, RETR, LIST, NLST, MLSD, STOR or APPE sends
    only the reply: no data connection is offered - except that an overridden RETR, LIST,
    NLST, MLSD, STOR or APPE whose reply starts with 1 replaces only the preliminary 150
    reply, and the data connection is then used as without an override. The reply CLOSE closes the control
    connection instead of answering, e.g. 'PWD=CLOSE'. Several overrides for one VERB are
    answered in the order given, one per command, the last repeating for the rest, e.g.
    'CWD=550 No such directory' 'CWD=250 OK'. In a reply, {DATAPORT} stands for
    the data listener's port and {DATAPORT_HI} and {DATAPORT_LO} for its two PASV numbers,
    e.g. 'PASV=227 Entering Passive Mode (127,0,0,2,{DATAPORT_HI},{DATAPORT_LO})'.

.PARAMETER FtpData
    The file served by RETR, and the listing served by LIST, in -Ftp mode, with the
    same backslash escapes as Response.
    Default empty.

.PARAMETER FtpProxyProtocol
    With -Ftp, for curl's --haproxy-protocol: read a PROXY protocol version 1 line, when
    one is there, first on the control connection and first on each passive data
    connection, before any TLS (BL-3191). It is not answered. request.bin holds the
    control connection's line, and transcript.txt holds a "= PROXY line on the ... connection"
    line for each, or "= no PROXY line on the data connection: first byte 0xNN".

.PARAMETER Smtp
    Serve one SMTP session instead of HTTP responses: send a greeting, then read
    curl's command lines one at a time and answer each from a table of replies, as -Ftp
    does. request.bin then holds every line curl sent, the message body after DATA
    included, and transcript.txt holds both directions, each line prefixed "> " (curl)
    or "< " (server). Response, Connections, ResponseDelayMilliseconds and Reset are
    ignored. With -Tls it serves implicit TLS from the first byte, as smtps:// expects.

    The default replies (RFC 5321) are: greeting 220 localhost ESMTP; EHLO a multiline
    250 advertising AUTH PLAIN LOGIN CRAM-MD5, STARTTLS (left out once the session is
    TLS), SIZE 1000000, 8BITMIME and SMTPUTF8; HELO 250; AUTH 235, after the 334
    continuations the mechanism needs (PLAIN without an initial response one, LOGIN one
    per credential it still lacks, CRAM-MD5 one challenge), each continuation line curl
    sends recorded like a command; MAIL 250; RCPT 250; DATA 354, then every line up to
    and including the lone "." that ends the body, then 250; VRFY 250; EXPN 250; HELP
    214; NOOP 250; RSET 250; QUIT 221 (and the session ends); and 502 for any other
    command. STARTTLS is answered 220 and the session is then served over TLS with the
    same throwaway certificate as -Tls (curl needs -k), with a "= TLS handshake completed
    on the control connection" line in transcript.txt.

.PARAMETER SmtpReply
    Overrides for the SMTP reply table, each 'VERB=reply' with the same backslash escapes
    as Response, e.g. 'RCPT=550 no such user'. The reply is sent as given with CRLF
    appended; a multiline reply is written with \r\n between its lines. VERB is a command
    name in capitals, GREETING for the greeting, or DATADONE for the reply sent after the
    message body. An overridden AUTH sends only the reply, with no continuations. An
    overridden DATA whose reply starts 354 still reads the body, and an overridden
    STARTTLS whose reply starts 220 still switches to TLS. The reply CLOSE and the use of
    several overrides for one VERB work as in FtpReply.

.PARAMETER SmtpIdleMilliseconds
    How long, in -Smtp mode, the server waits for curl's next line before it hangs up.
    Default 5000.

.PARAMETER SmtpMaxMessageBytes
    In -Smtp mode, a cap on the message body after DATA's 354: once the body lines read
    pass this many bytes (checked at the end of each line), the server stops reading,
    sends the DATADONE reply (default 552 5.3.4 Message exceeds the size limit) and closes
    the connection under curl, as a server refusing a message past its size limit
    part-way through does, and transcript.txt notes it. Default -1: no cap, read up to the
    lone "." line. The bytes counted are the lines as sent, line endings and
    dot-stuffing included.

.PARAMETER Imap
    Serve one IMAP4rev1 session instead of HTTP responses: send an untagged
    greeting, then read curl's tagged commands one at a time and answer each with its
    untagged data and a tagged completion that echoes curl's tag (A001 OK ...), from a
    table of replies. A command line ending in a literal {n} is answered "+ Ready for
    literal data" (nothing for a non-synchronizing {n+}) and its n bytes and the rest of
    the command are read before the reply, so an APPEND upload is recorded whole.
    request.bin then holds every byte curl sent, literals included, and transcript.txt
    holds both directions, each line prefixed "> " (curl) or "< " (server). Response,
    Connections, ResponseDelayMilliseconds and Reset are ignored. With -Tls it serves
    implicit TLS from the first byte, as imaps:// expects.

    The default replies (RFC 3501) are: greeting
    * OK [CAPABILITY IMAP4rev1 STARTTLS AUTH=PLAIN AUTH=LOGIN] ready; CAPABILITY the same
    list (STARTTLS left out once the session is TLS); LOGIN OK; AUTHENTICATE OK, after
    the "+" continuations the mechanism needs (PLAIN without an initial response one,
    LOGIN one per credential it still lacks), each continuation line curl sends recorded
    like a command; SELECT and EXAMINE FLAGS, * 2 EXISTS, * 0 RECENT,
    * OK [UIDVALIDITY 1] and * OK [UIDNEXT 3], then OK [READ-WRITE] or [READ-ONLY];
    FETCH and UID FETCH * <n> FETCH (<item> {length}) carrying ImapMessage as a literal,
    for the first message number curl named and echoing the item it asked for; LIST two
    mailboxes, INBOX and Sent; SEARCH and UID SEARCH * SEARCH 1 2; APPEND OK once its
    literal has arrived; NOOP OK; LOGOUT * BYE then OK (and the session ends); and BAD
    for any other command. STARTTLS is answered OK and the session is then served over
    TLS with the same throwaway certificate as -Tls (curl needs -k), with a
    "= TLS handshake completed on the control connection" line in transcript.txt.

.PARAMETER ImapReply
    Overrides for the IMAP reply table, each 'COMMAND=reply' with the same backslash
    escapes as Response, e.g. 'LOGIN=NO denied'. COMMAND is the command name in capitals,
    'UID FETCH' or 'UID SEARCH' for a UID command, or GREETING for the greeting. The reply
    is written without the tag: its last line is sent with curl's tag in front and any
    lines before it, separated by \r\n, are sent as given, so
    'SELECT=* 0 EXISTS\r\nOK [READ-WRITE] done' serves an empty mailbox. The greeting is
    sent exactly as given. An overridden AUTHENTICATE sends only the reply, with no
    continuations; an overridden STARTTLS whose last line starts OK still switches to
    TLS; a literal is always read after its "+" continuation, whatever the reply. The
    reply CLOSE and the use of several overrides for one COMMAND work as in FtpReply.

.PARAMETER ImapMessage
    The message FETCH and UID FETCH serve as a literal in -Imap mode, with the same
    backslash escapes as Response. Default a four-line message ending in CRLF:
    From: sender@example.com, To: recipient@example.com, Subject: Recorded, a blank line
    and "Hello from the recorder.".

.PARAMETER ImapIdleMilliseconds
    How long, in -Imap mode, the server waits for curl's next line before it hangs up.
    Default 5000.

.PARAMETER Pop3
    Serve one POP3 session instead of HTTP responses: send a greeting, then read
    curl's command lines one at a time and answer each from a table of replies, as -Smtp
    does. A multi-line reply ends with a lone "." line and every line of it that starts
    with "." is dot-stuffed (RFC 1939 3). request.bin then holds every line curl sent and
    transcript.txt holds both directions, each line prefixed "> " (curl) or "< " (server),
    multi-line replies as sent, stuffing included. Response, Connections,
    ResponseDelayMilliseconds and Reset are ignored. With -Tls it serves implicit TLS from
    the first byte, as pop3s:// expects.

    The default replies (RFC 1939, RFC 2449, RFC 5034) are: greeting
    +OK POP3 ready <1896.697170952@localhost>, the timestamp APOP digests; CAPA a
    multi-line list of USER, SASL PLAIN LOGIN, STLS (left out once the session is TLS),
    TOP and UIDL; USER +OK; PASS +OK; APOP +OK; AUTH +OK, after the "+" continuations the
    mechanism needs (PLAIN without an initial response one, LOGIN one per credential it
    still lacks), each continuation line curl sends recorded like a command, and AUTH
    without a mechanism a multi-line list of PLAIN and LOGIN; a maildrop of two copies of
    Pop3Message, so STAT +OK 2 <both sizes>, LIST a multi-line listing of both and
    LIST n the one line +OK n <size>; RETR n Pop3Message multi-line; TOP n k its headers,
    the blank line and its first k body lines, multi-line; UIDL a multi-line listing of
    uid-1 and uid-2 and UIDL n one line; DELE +OK; RSET +OK; NOOP +OK; QUIT +OK (and the
    session ends); and -ERR for any other command. STLS is answered +OK and the session is
    then served over TLS with the same throwaway certificate as -Tls (curl needs -k), with
    a "= TLS handshake completed on the control connection" line in transcript.txt.

.PARAMETER Pop3Reply
    Overrides for the POP3 reply table, each 'VERB=reply' with the same backslash escapes
    as Response, e.g. 'PASS=-ERR denied'. VERB is a command name in capitals or GREETING
    for the greeting. The reply is sent exactly as given with CRLF appended, so a
    multi-line reply is written with \r\n between its lines and ends in its own "."
    line, e.g. 'LIST=+OK\r\n.' for an empty maildrop. An overridden AUTH sends only the
    reply, with no continuations, and an overridden STLS whose reply starts +OK still
    switches to TLS. The reply CLOSE and the use of several overrides for one VERB work
    as in FtpReply.

.PARAMETER Pop3Message
    The message RETR and TOP serve, and whose length LIST and STAT report, in -Pop3 mode,
    with the same backslash escapes as Response. It is dot-stuffed as it is sent. Default
    a six-line message ending in CRLF: From: sender@example.com, To:
    recipient@example.com, Subject: Recorded, a blank line, "Hello from the recorder."
    and ".A line that starts with a dot.", which exercises the stuffing.

.PARAMETER Pop3IdleMilliseconds
    How long, in -Pop3 mode, the server waits for curl's next line before it hangs up.
    Default 5000.

.PARAMETER SaslChallenge
    Scripted SASL exchanges for -Smtp, -Imap and -Pop3, each 'MECHANISM=line' with the
    same backslash escapes as Response, e.g. 'DIGEST-MD5=334 bm9uY2U9...'. When curl
    starts AUTH (AUTHENTICATE in IMAP) with a mechanism named here, the server sends that
    mechanism's lines in the order given instead of the default continuations. A
    continuation line - one starting 334 in SMTP, + in IMAP, "+ " or a lone + in POP3 - is
    sent and curl's next line read and recorded; any other line is the final answer and
    ends the exchange (in IMAP it is sent tagged, e.g. 'XOAUTH2=NO denied'). When every
    scripted line was a continuation, the default success follows (235, OK, +OK). This
    drives what the fixed tables cannot: a DIGEST-MD5 challenge and rspauth, an NTLM type 2
    message, an XOAUTH2 error challenge, or a refusal after a response. Overrides of AUTH
    (AUTHENTICATE) still win over it. Default none.

.PARAMETER Raw
    Serve one TCP conversation driven by scripted replies instead of HTTP
    responses, for a protocol the script has no mode for, such as DICT (RFC 2229), Gopher
    (RFC 1436), TELNET (RFC 854) or MQTT 3.1.1. The server accepts one connection and
    then, repeatedly, reads what curl sends until curl pauses for RawIdleMilliseconds or
    closes its end, and sends the next RawReply. After the last reply it goes on reading
    until curl closes or goes idle, then closes the connection. With RawReplyFirst the
    first reply is sent before anything is read. A pause in which curl sent nothing
    still counts: the next reply is sent regardless.

    request.bin then holds every byte curl sent, in order, and transcript.txt holds
    both directions, each burst split into lines after each LF and each line prefixed
    "> " (curl) or "< " (server). A line's closing CRLF is not shown; every other byte
    outside printable ASCII is written \xHH, and a backslash as \\. The line
    "= curl closed the connection" marks curl hanging up. Response, Connections,
    ResponseDelayMilliseconds, Reset, HoldOpenMilliseconds and RespondAfterBodyBytes are
    ignored. With -Tls the conversation is TLS 1.2 from the first byte, as gophers://
    or mqtts:// expects, with the same throwaway certificate as -Tls (curl needs -k):
    request.bin and transcript.txt hold the decrypted bytes, transcript.txt opens with
    "= TLS handshake completed", and the server sends a TLS close_notify before it
    closes. A burst then ends when a read of the decrypted stream has not completed
    within RawIdleMilliseconds. Combining it with -Ftp, -Smtp, -Imap, -Pop3, -Ldap, -Tftp
    or -NoServer is refused.

.PARAMETER RawReply
    The replies -Raw sends, one per pause in what curl sends, in order, each with the
    same backslash escapes as Response, \xHH included, so a binary packet such as an
    MQTT CONNACK is given as '\x20\x02\x00\x00'. Each is sent exactly as given; the
    script adds no line ending. Default none: curl is only listened to.

    For a WebSocket upgrade (ws://, wss://), a reply may carry {WS_ACCEPT}, which is
    replaced, when the reply is sent, with the RFC 6455 accept value of the last
    Sec-WebSocket-Key curl has sent on the connection (base64 of the SHA-1 of the key and
    258EAFA5-E914-47DA-95CA-C5AB0DC85B11), so a 101 can answer curl's random key, e.g.
    'HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {WS_ACCEPT}\r\n\r\n\x81\x05hello'
    followed by server frames written in \xHH. Curl's frames after the upgrade (a masked
    PONG, a CLOSE) are then recorded like any other burst.

    For RTSP (rtsp://), a reply may carry {CSEQ}, which is replaced, when the reply is
    sent, with the value of the last CSeq field curl has sent on the connection, so each
    response echoes the request it answers, e.g.
    'RTSP/1.0 200 OK\r\nCSeq: {CSEQ}\r\nPublic: OPTIONS\r\n\r\n'. A 401 and the reply
    to the retried request are given as two replies, one per pause.

.PARAMETER RawReplyFirst
    With -Raw, send the first RawReply as soon as the connection is accepted, before
    reading anything, for a protocol where the server speaks first, such as DICT's 220
    banner or TELNET's option negotiation.

.PARAMETER RawIdleMilliseconds
    How long, in -Raw mode, a pause in what curl sends must last before the server
    treats the burst as complete and sends the next reply, and, after the last reply,
    before it hangs up. Default 1000.

.PARAMETER Ldap
    Serve LDAPv3 (RFC 4511) instead of HTTP responses, for ldap:// (and, with -Tls,
    ldaps://). The server accepts one connection after another until curl exits - the
    Windows build opens two: curl's own connect, which sends nothing, then WinLDAP's - and
    on each reads one whole BER LDAPMessage at a time (both length forms) and answers it by
    operation, echoing curl's message ID: a bindRequest with a bindResponse; a searchRequest
    with a searchResultEntry for each -LdapEntry that applies, then a searchResultDone; an
    extendedRequest with an extendedResponse; compare, add, delete, modify and modify DN
    with their own response; an unbindRequest by closing the connection; an abandonRequest
    with nothing. Every result code is 0 (success) unless -LdapReply says otherwise, except
    an extended or unknown operation's, which is 2 (protocolError). A connection on which
    curl sends nothing for LdapIdleMilliseconds is closed.

    A StartTLS extendedRequest (1.3.6.1.4.1.1466.20037, sent by the OpenLDAP build for --ssl
    and --ssl-reqd, ADR-0076) is answered protocolError like any extended operation; with
    -LdapReply 'EXTENDED=0' it is answered success with the OID as responseName, and the
    connection then switches to TLS 1.2 with the same throwaway certificate as -Tls (curl
    needs -k), noted "= TLS handshake completed" (or "failed") in transcript.txt.

    Once a bind has installed a SASL security layer (NTLM sealing, DIGEST-MD5
    confidentiality), what curl sends is no longer an LDAPMessage: a message that does not
    start with 30 is read as a security-layer buffer (a four-byte big-endian length and that
    many bytes), recorded as "> SASL-wrapped buffer of <n> bytes: <hex>", and the connection
    is closed, since the recorder cannot unseal it.

    request.bin then holds every byte curl sent, in order, and transcript.txt one line per
    event: "= connection <n> accepted"; for each message curl sent, "> #<id> <decoded>"
    (e.g. '> #2 searchRequest base "dc=example,dc=com" scope 2 deref 0 sizeLimit 0
    timeLimit 0 typesOnly 00 filter (&(cn=a*)(!(mail=*))) attributes [cn, mail]', a bind's
    name and simple password or SASL mechanism and credentials in hex, any other
    authentication choice by its tag and hex, any controls in hex) then ">   <the whole
    message in hex>"; for each reply, "< #<id> <operation> <result code>"; and
    "= curl closed the connection or went idle", "= server closed the connection" or
    "= recorder could not answer: <why>" (a message it cannot decode ends that connection,
    not the recording). Response, Connections, ResponsesPerConnection,
    ResponseDelayMilliseconds, Reset, HoldOpenMilliseconds and RespondAfterBodyBytes are
    ignored. Combining it with -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Tftp or -NoServer is
    refused. WinLDAP ignores curl's -m, so give -CurlTimeoutMilliseconds too.

.PARAMETER LdapEntry
    The entries -Ldap's searches return, one per element, each written as LDIF lines
    (RFC 2849) with the same backslash escapes as Response: 'dn: <dn>' then one
    '<type>: <value>' or '<type>:: <base64>' line per value, lines separated by \n, e.g.
    'dn: cn=alice,dc=example,dc=com\ncn: alice\nmail: alice@example.com'. Values of one
    type are sent as one attribute, types in the order first given. An entry whose dn is
    empty ('dn: \nsupportedSASLMechanisms: GSS-SPNEGO') is the root DSE: it answers every
    search of the empty base, and every other entry answers every other search, whatever its
    base, scope, filter and attributes. Default none: searches find nothing.

.PARAMETER LdapReply
    Overrides for -Ldap's answers, each 'OPERATION=<code>[|<diagnostic>[|<sasl hex>[|<matched
    DN hex>]]]'. OPERATION is BIND, SEARCH (a search of a non-empty base), ROOTDSE (a search
    of the empty base), EXTENDED, COMPARE, or OP<tag> for another operation by its
    application tag in hex (e.g. OP66 for modify). <code> is the LDAPResult resultCode in
    decimal; <diagnostic> the diagnosticMessage; <sasl hex> becomes a bindResponse's
    serverSaslCreds (any other response's responseValue, tag [11]), e.g. an NTLM
    CHALLENGE_MESSAGE with 'BIND=14||4E544C4D...'; <matched DN hex> becomes the matchedDN's
    bytes, which a Sicily NTLM bind (MS-ADTS 5.1.1.1.3) reads its challenge from, e.g.
    'BIND=0|||4E544C4D...'. CLOSE closes the connection instead of answering, and SILENT
    sends nothing. Several overrides for one OPERATION are used in the order given, the last
    repeating for the rest, e.g. 'BIND=14||<challenge>' 'BIND=0'. A search's entries are sent
    whatever its code.

.PARAMETER LdapIdleMilliseconds
    How long, in -Ldap mode, the server waits for curl's next message before it closes the
    connection. Default 5000.

.PARAMETER CurlTimeoutMilliseconds
    Kill curl if it has not exited after this many milliseconds, and write killed to
    exitcode.txt instead of an exit code. Default 0: wait for curl however long it runs. Use
    it where curl's own -m does not reach, such as WinLDAP's blocking calls, which wait
    forever for a reply that never comes.

.PARAMETER Tftp
    Serve one TFTP transfer (RFC 1350) over UDP instead of HTTP responses: bind
    <ListenAddress>:<Port> for UDP, wait for curl's first datagram, and answer it from a
    new UDP port, the server's transfer identifier (RFC 1350, section 4), for the rest
    of the transfer. A read request (RRQ) is answered with TftpData in DATA blocks, each
    sent once curl has acknowledged the one before; a write request (WRQ, curl -T) is
    answered with ACKs, and the DATA curl sends is written to upload.bin. The transfer
    ends after the last block (the first one shorter than the block size) is sent and
    acknowledged or received and acknowledged, or when curl sends an ERROR.

    When curl's request carries options (RFC 2347), the first reply is an OACK accepting
    the ones the server knows: blksize (RFC 2348, capped at 65464; a value below 8 is
    left out), tsize (RFC 2349: TftpData's length for a read, curl's own value echoed
    for a write) and timeout (echoed). A request with no option the server knows gets no
    OACK: a read starts with DATA 1, a write with ACK 0. An unanswered packet is sent
    again after TftpIdleMilliseconds of silence, at most three times, and then the
    server gives up. A first datagram that is neither RRQ nor WRQ is answered with
    ERROR 4. Datagrams curl sends to <Port> after the first, such as a repeated request,
    are recorded and not answered. Mode (octet or netascii) is recorded, not acted on:
    TftpData is sent exactly as given.

    request.bin then holds every datagram curl sent, in order, and transcript.txt holds
    one line per datagram in either direction: "> " for curl's and "< " for the
    server's, then "curl:<port> -> server:<port>" (or the reverse) naming both UDP
    ports, then the datagram's bytes, printable ASCII as is, a backslash as \\ and every
    other byte as \xHH, e.g. "> curl:52001 -> server:18069 \x00\x01file.txt\x00octet\x00".
    Response, Connections, ResponseDelayMilliseconds, Reset, HoldOpenMilliseconds and
    RespondAfterBodyBytes are ignored. Combining it with -Ftp, -Smtp, -Imap, -Pop3, -Raw,
    -Ldap, -Tls or -NoServer is refused.

.PARAMETER TftpData
    The file a read request is served, in -Tftp mode, with the same backslash escapes as
    Response. Default empty: a read gets one empty DATA block.

.PARAMETER TftpReply
    Replaces the server's first reply in -Tftp mode with this datagram, with the same
    backslash escapes as Response, e.g. '\x00\x05\x00\x01File not found\x00' for an
    ERROR 1, or '\x00\x06blksize\x001024\x00' for an OACK of the server's choosing. It
    is sent from the new port exactly as given. When it is an OACK (opcode 6) the
    transfer then goes on as after the server's own OACK, with the block size it names
    (512 when it names none); anything else ends the transfer, and whatever curl sends
    until it stays silent for TftpIdleMilliseconds is recorded. Default empty: the server
    answers as described under Tftp.

.PARAMETER TftpIdleMilliseconds
    How long, in -Tftp mode, the server waits for curl's next datagram before it sends
    its last packet again (or, after three resends, gives up). Default 2000.

.PARAMETER QuicInitial
    Record the QUIC client Initial packets curl sends for --http3-only, and answer nothing:
    bind <ListenAddress>:<Port> for UDP and keep every datagram curl sends to it until curl
    exits. Nothing answers, so curl gives up; give it --connect-timeout in CurlArgs. Then
    run the C# file-based app Run-QuicInitialRecorder.cs (it needs the .NET 10 SDK's dotnet
    on PATH; the first run builds it), which removes each version 1 Initial packet's header
    and AEAD_AES_128_GCM protection with the client Initial keys RFC 9001 section 5.2
    derives from its Destination Connection ID, and puts the CRYPTO frames back together at
    their offsets. In place of request.bin it writes, beside stdout.bin, stderr.txt and
    exitcode.txt:

      datagrams.bin    every datagram curl sent, in arrival order, each preceded by its
                       length as a two-byte big-endian number
      clienthello.bin  the decrypted CRYPTO data from offset 0, contiguous: the TLS
                       handshake message ClientHello, type byte and three-byte length first
      clienthello.txt  one line per packet (version, connection IDs, packet number, its
                       frames), then the ClientHello's server_name, ALPN list,
                       quic_transport_parameters (one per line, id, name, hex value and
                       integer value) and extension types in order

    `dotnet run --file FileBasedApps/Run-QuicInitialRecorder.cs -- --self-test` checks the decryption: it
    decrypts RFC 9001 Appendix A.2's protected client Initial and compares it with that
    appendix's unprotected CRYPTO frame and PADDING, printing "self-test passed" and
    exiting 0. Only builds whose curl --version lists HTTP3 can send an Initial: on Windows
    the supplementary 8.22.0_2 and static 8.21.0 builds, not the Git for Windows reference
    build, so give -Curl. Response and the TCP, TLS and other session parameters are
    ignored. Combining it with -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap, -Tftp, -Tls,
    -NoServer, -LibcurlWebSocket or -LibcurlRtsp is refused.

.PARAMETER DnsQuery
    Record the DNS queries curl sends over UDP, and answer nothing: bind
    <ListenAddress>:<Port> for UDP and keep every datagram curl sends to it until curl
    exits, as -QuicInitial does, but decrypt nothing. In place of request.bin it writes
    datagrams.bin, beside stdout.bin, stderr.txt and exitcode.txt: every datagram in
    arrival order, each preceded by its length as a two-byte big-endian number. An empty
    datagrams.bin says curl sent this port no query. Point curl at the port with
    --dns-servers (a build with c-ares) or, to see whether a build honours the debug-build
    variable the upstream test suite uses, -CurlEnvironment 'CURL_DNS_SERVER=127.0.0.1:<Port>'.
    Nothing answers, so a query curl does send times out; give it --connect-timeout in
    CurlArgs. Combining it with -QuicInitial, -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap,
    -Tftp, -Tls, -NoServer, -LibcurlWebSocket or -LibcurlRtsp is refused.

.PARAMETER CurlEnvironment
    Environment variables to set for curl's process only, each 'NAME=value', on top of
    the environment the script inherits. Default: none.

.PARAMETER Tls
    Answer each connection over TLS 1.2 instead of plain TCP, so the recorder can stand
    in for an HTTPS server or an HTTPS proxy. The certificate served
    is a throwaway self-signed RSA 2048 certificate for CN=127.0.0.1 (subject
    alternative name IP 127.0.0.1), made for this run and valid for one day; curl needs
    -k (or --proxy-insecure for a proxy) to accept it. request.bin, and the Response
    matching, hold the decrypted bytes, not the TLS records. The certificate is never
    added to a certificate store, and its key container is deleted when the run ends.
    A connection whose handshake fails is recorded as empty. -Reset resets the connection
    before any handshake. With -Ftp it serves implicit FTPS: the control connection is TLS
    from its first byte, as ftps:// expects; with -Smtp, implicit SMTPS, as
    smtps:// expects; with -Imap, implicit IMAPS, as imaps:// expects;
    with -Pop3, implicit POP3S, as pop3s:// expects; with -Raw, the raw conversation
    over TLS from its first byte, as gophers:// expects; with -Ldap, every connection TLS
    from its first byte, as ldaps:// expects. A -Raw connection whose
    handshake fails is recorded as empty too, and -Ldap notes a failed one in transcript.txt.

.PARAMETER TlsRootCertificateFile
    With -Tls, serve a certificate issued by a throwaway private root CA in place of the
    self-signed one, and write that root's PEM to this path so curl can be given
    --cacert <path>. Neither certificate names a revocation endpoint, so the
    Schannel build's revocation check of the leaf ends "status unknown" (observed while
    building the Curl port; re-measure before a Surl test relies on it). The root's key is never written; the file is left for the caller to delete.

.PARAMETER TlsProtocol
    With -Tls and no session mode, the TLS versions the server accepts: Tls12 (the
    default), Tls13, or Tls12AndTls13. Use it to measure which versions curl negotiates
    or refuses. The -Ftp, -Smtp, -Imap, -Pop3 and -Raw sessions always serve TLS 1.2.

.PARAMETER TlsRenegotiationOff
    With -Tls and no session mode (or with -Raw), serve TLS with renegotiation refused
    (SslServerAuthenticationOptions.AllowRenegotiation = false), as Surl does (ADR-0006,
    section 4). Windows PowerShell's .NET Framework SslStream cannot refuse it, so the
    handshake is run by a small TLS relay, a C# file-based app this script writes under
    %TEMP%\SurlRecorder and starts with `dotnet run` (it needs the .NET 10 SDK): the relay
    listens on ListenAddress:Port, shakes hands with the same throwaway certificate and
    -TlsProtocol versions, and forwards the plaintext to the recorder's own server on an
    ephemeral loopback port, so request.bin and the Response matching work as with -Tls.
    A connection whose handshake fails is never forwarded, so it records nothing. Not
    combined with -Reset. With -Raw the relay's -TlsProtocol versions apply (TLS 1.2 by
    default), and transcript.txt has no "= TLS handshake completed" line and the raw
    session sends no close_notify of its own: the relay shakes hands and, once the raw
    session closes, sends close_notify.

.PARAMETER TlsAlpn
    With -Tls and no session mode (or with -Raw), the ALPN protocol IDs the TLS server
    offers, in preference order, e.g. -TlsAlpn h2,http/1.1 (a comma-separated string or
    an array). Without it the server offers no ALPN, as before. .NET Framework's
    SslStream has no ALPN, so the handshake is run by the same TLS relay as
    -TlsRenegotiationOff (renegotiation stays allowed unless that is given too). The
    agreed protocol is written to alpn.txt in OutDirectory, one line per completed
    handshake: the protocol ID (h2, http/1.1, ...) or "none" when curl offered no ALPN or
    none in common; an empty alpn.txt means no handshake completed. Once h2 is agreed
    curl speaks HTTP/2, which the HTTP mode cannot read, so record it with -Raw:
    -Tls -TlsAlpn h2,http/1.1 -Raw -RawReply '\x00\x00\x00\x04\x00\x00\x00\x00\x00'
    serves an empty SETTINGS frame, and request.bin holds the connection preface
    PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n, curl's SETTINGS and its first HEADERS. Not
    combined with -Reset.

.PARAMETER TlsSrp
    Serve TLS-SRP (RFC 5054) with Surl's own hand-built server, for curl's
    --tlsauthtype SRP (BL-566, ADR-0122). No certificate is used, so -Tls is not given.
    The handshake is run by the C# file-based app FileBasedApps/Run-TlsSrpRelay.cs
    (it needs the .NET 10 SDK's dotnet), which forwards the plaintext to the recorder's
    own server like the -TlsRenegotiationOff relay, so request.bin and the Response
    matching work as usual. It knows one account, TlsSrpUser with TlsSrpPassword, in
    RFC 5054's 2048-bit group with salt TlsSrpSalt, and every byte it draws (the server
    random, b and each explicit IV) is TlsSrpRandom repeated, so a test can replay the
    recording. It writes every byte curl sent on connection n to client-<n>.bin and
    every byte the server sent to server-<n>.bin in OutDirectory, n counting from 1, and
    prints each handshake's outcome. A connection whose handshake fails is never
    forwarded. Not combined with -Tls, a session mode but -Raw, -Reset or -UnixSocket.

.PARAMETER TlsSrpUser
    With -TlsSrp, the account's user name. Default jsmith, upstream's test user.

.PARAMETER TlsSrpPassword
    With -TlsSrp, the account's password. Default abc, upstream's test password.

.PARAMETER TlsSrpSalt
    With -TlsSrp, the account's salt in hex. Default 16 bytes 00 01 ... 0F.

.PARAMETER TlsSrpRandom
    With -TlsSrp, the bytes in hex the server draws, repeated as far as it needs. Default
    the 32 bytes 20 21 ... 3F.

.PARAMETER FtpIdleMilliseconds
    How long, in -Ftp mode, the server waits for curl's next command before it hangs up.
    Default 5000. Raise it to measure a wait longer than five seconds, such as curl's
    60-second accept timeout when an active-mode data connection never arrives.

.PARAMETER FtpMaxUploadBytes
    In -Ftp mode, how many bytes STOR and APPE read from the data connection before the
    server stops reading and closes it under curl, then sends the STORDONE reply. Default
    -1: no cap, read until curl closes. Use it with -FtpReply 'STORDONE=552 ...' to measure
    what curl does when a server refuses an upload past its size limit part-way through.
    FtpUploadCapClose chooses how the capped data connection is closed.

.PARAMETER FtpUploadCapClose
    With FtpMaxUploadBytes, how the data connection is closed once the cap is read. Close
    (the default) closes the socket as it stands, so whether curl sees a FIN or a reset
    depends on the bytes left unread. Reset closes it with a zero linger time, a TCP RST.
    Graceful sends close_notify (on a TLS data connection) and FIN, then reads and discards what curl still sends until curl closes or
    FtpUploadLingerMilliseconds pass, then closes the socket and sends the STORDONE reply -
    the order of a server that lingers before it replies. With Graceful, transcript.txt
    gains a line saying how many bytes were discarded and whether curl closed in time.

.PARAMETER FtpUploadLingerMilliseconds
    With -FtpUploadCapClose Graceful, how long the discarding goes on at most. Default
    2000, the lingering close time of ADR-0021. -1: no bound, until curl closes (a read
    that waits five seconds without a byte still ends it).

.PARAMETER Curl
    The upstream curl executable to run. Defaults to curl 8.21.0 from Git for Windows'
    mingw64 directory, found beside git.exe. Whatever the path, the file's SHA-256 must
    match a build pinned in UpstreamCurlBuilds.json or the script refuses to run it
    (ADR-0003): the Curl port reports upstream's own version number, so only the file
    itself can tell the two apart.

.PARAMETER LibcurlWebSocket
    Run the C# file-based app Run-LibcurlWebSocketScript.cs in place of curl, so the WebSocket
    frames only libcurl's API sends - curl_ws_send's text, binary, fragments (CONT), PING,
    PONG and CLOSE with a code - can be measured (ADR-0071 decision 10). It loads the pinned
    libcurl (Libcurl), runs curl_easy_perform with CURLOPT_CONNECT_ONLY 2 on the URL, then
    one call per step. CurlArgs are its arguments: the ws:// URL, then the steps, each
    send:<FLAGS>:<payload> (FLAGS '+'-joined from TEXT, BINARY, CONT, CLOSE, PING and PONG;
    the payload with the backslash escapes \r \n \t \0 \\ and \xHH), send*<count>:<FLAGS>:<payload>
    (the payload repeated count times, for a message too long for a command line, e.g.
    send*2097152:BINARY:a; a payload libcurl takes in part is sent on from where it stopped)
    or recv (one curl_ws_recv, waiting up to --recv-timeout <ms>, default 5000, for data;
    give '--recv-timeout','60000' first in CurlArgs when the recorder must read megabytes
    before it replies). Use it with
    -Raw and a 101 carrying {WS_ACCEPT}: request.bin then holds the upgrade request and the
    masked frames, transcript.txt both directions, stdout.bin one line per call with the
    CURLcode it returned (and, for recv, the curl_ws_frame flags, offset, bytesleft and
    bytes), and exitcode.txt the driver's exit code: 0 once every step ran, 1 when
    curl_easy_perform failed, 2 for a malformed step, 3 when the library is not pinned.
    Combining it with -Curl is refused, and so is running it outside Windows: the Linux and
    macOS builds pinned in UpstreamCurlBuilds.json are static and carry no shared libcurl.
    Needs dotnet on PATH; the first run builds the app, which takes a while.

.PARAMETER LibcurlRtsp
    Run the C# file-based app Run-LibcurlRtspScript.cs in place of curl, so the RTSP requests
    only libcurl's API sends - every one but OPTIONS - and its interleaved receive can be
    measured (ADR-0074 decision 12). It loads the pinned libcurl (Libcurl), sets CURLOPT_URL on
    one easy handle and runs the steps in order on it, so the requests share a connection and
    each option stays set for the requests after it. CurlArgs are its arguments: optionally
    --timeout <ms> (CURLOPT_TIMEOUT_MS of each request, default 10000), the rtsp:// URL, then the
    steps. A step is a request - OPTIONS, DESCRIBE, ANNOUNCE, SETUP, PLAY, PAUSE, TEARDOWN,
    GET_PARAMETER, SET_PARAMETER, RECORD or RECEIVE, each CURLOPT_RTSP_REQUEST and one
    curl_easy_perform - or an option: stream-uri:<text> (CURLOPT_RTSP_STREAM_URI),
    transport:<text> (CURLOPT_RTSP_TRANSPORT), session-id:<text> (CURLOPT_RTSP_SESSION_ID),
    client-cseq:<n> (CURLOPT_RTSP_CLIENT_CSEQ), body:<bytes> (the body of ANNOUNCE,
    GET_PARAMETER and SET_PARAMETER through CURLOPT_COPYPOSTFIELDS), upload:<bytes> (the same
    through CURLOPT_UPLOAD and a read callback) or no-body; text and bytes take the backslash
    escapes \r \n \t \0 \\ and \xHH. Use it with -Raw and one RawReply per request, each
    carrying {CSEQ}: request.bin then holds every request, transcript.txt both directions,
    stdout.bin one line per step - for a request its CURLcode, status, CURLINFO_RTSP_SESSION_ID,
    CURLINFO_RTSP_CSEQ_RECV, the next CSeq, the response body and each interleaved packet the
    CURLOPT_INTERLEAVEFUNCTION callback received - and exitcode.txt the driver's exit code: 0
    once every step ran, whatever each returned, 2 for a malformed step, 3 when the library is
    not pinned. A RECEIVE step reads the interleaved packets ($, channel, two-byte length,
    payload) a RawReply sends. Combining it with -Curl or -LibcurlWebSocket is refused, and so
    is running it outside Windows. Needs dotnet on PATH; the first run builds the app.

.PARAMETER Libcurl
    The shared libcurl -LibcurlWebSocket or -LibcurlRtsp loads. Defaults to libcurl-4.dll beside
    the reference curl.exe in Git for Windows' mingw64 directory. Its SHA-256 must match an
    entry of kind library in UpstreamCurlBuilds.json, so a pinned curl.exe is refused here and
    a pinned libcurl is refused as -Curl. Needs -LibcurlWebSocket or -LibcurlRtsp.

.PARAMETER ListenAddress
    The address the server (and, with -Ftp, its passive data listener, named in PASV's
    227 reply) binds. Default 127.0.0.1. Surl refuses -Curl wsl.exe, which the
    Curl port's copy of this script uses to reach the Linux build: only a build pinned in
    UpstreamCurlBuilds.json may run (ADR-0003), and a curl inside WSL cannot be
    checksummed from Windows.

.PARAMETER UnixSocket
    Listen on a Unix domain socket at this path instead of ListenAddress:Port, for
    measuring curl's --unix-socket (ADR-0094). The HTTP responses are served exactly as on
    TCP, with -Tls if given; with -Ftp the FTP session control connection is served on the
    socket while its data listener stays on ListenAddress (BL-605); every other session mode, -Reset, -NoServer and the TLS relay are
    refused, and Port need not be given. The path must not exist: the script creates the
    socket file and deletes it when curl has finished. Needs PowerShell 7 or later, whose
    .NET has System.Net.Sockets.UnixDomainSocketEndPoint; on Windows it needs Windows 10
    1803 or later, which supports AF_UNIX stream sockets.

.PARAMETER UnixSocketAbstract
    With UnixSocket, take its value as an abstract socket name, as curl's
    --abstract-unix-socket does: the socket binds a NUL byte followed by the name, so no
    file is created, checked for or deleted.

.PARAMETER NoServer
    Bind no port and serve nothing: run curl against a server the caller started, such
    as a local OpenSSH sshd, an LDAP server or an SMB share, which a PowerShell loopback
    server cannot speak. Only stdout.bin, stderr.txt and exitcode.txt are
    written; there is no request.bin, since the script sees none of the traffic. Port,
    Response, Connections, ResponsesPerConnection, ResponseDelayMilliseconds, Reset, HoldOpenMilliseconds,
    RespondAfterBodyBytes, FtpReply, FtpData, FtpIdleMilliseconds, FtpMaxUploadBytes,
    FtpUploadCapClose, FtpUploadLingerMilliseconds, SmtpReply,
    SmtpIdleMilliseconds, SmtpMaxMessageBytes, ImapReply, ImapMessage, ImapIdleMilliseconds, Pop3Reply,
    Pop3Message, Pop3IdleMilliseconds, LdapReply, LdapEntry, LdapIdleMilliseconds, TftpData,
    TftpReply, TftpIdleMilliseconds and
    ListenAddress are ignored, and Port need not be given. Combining it with a server
    mode, -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap, -Tftp or -Tls, is refused. StandardInput and Curl work as in every other mode.

.PARAMETER KerberosTestKdc
    Run the hand-built loopback KDC of ADR-0065 (Surl.Kerberos.TestKdc, through the C#
    file-based app Run-KerberosTestKdc.cs) while curl runs, so a pinned build's SSPI can get
    a real Kerberos ticket for --negotiate or SASL GSSAPI. The KDC serves the realm SURL.TEST
    on 127.0.0.1:88 over UDP and TCP for the user tester@SURL.TEST, whose password is
    KerberosPassword, and for the service principals in KerberosServicePrincipal. The script
    starts it, waits until it says it is listening, runs curl, then closes its standard input,
    which stops it. It writes two more files to OutDirectory:

      service.keytab  the service principals' keys as an MIT keytab, for surl --keytab and
                      for decrypting the AP-REQ curl sent
      kdc.log         one line per AS or TGS exchange: AS or TGS, the client principal, the
                      server principal, the ticket's enctype (- for an error) and the
                      RFC 4120 error code (0 for none), e.g.
                      AS tester@SURL.TEST krbtgt/SURL.TEST@SURL.TEST - 25

    It combines with the HTTP mode (a canned 401 with WWW-Authenticate: Negotiate), with
    -Smtp, -Imap and -Pop3 and -SaslChallenge, with -NoServer against a started
    surl --keytab service.keytab, and with every other mode. The pinned Windows client finds
    the KDC only through the SURL.TEST realm mapping of BL-265 (ksetup); without it curl never
    asks the KDC, kdc.log is empty and curl's failure is recorded like any other.

    Outside Windows the pinned build with Kerberos is the OpenLDAP build's MIT GSS-API
    (ADR-0078), which takes no password from -u: it uses a credential cache. So there the
    script also writes krb5.conf to OutDirectory (default realm SURL.TEST, its KDC TCP-only
    at 127.0.0.1:88, .surl.test mapped to SURL.TEST, no DNS and no reverse lookup), runs
    kinit tester@SURL.TEST from PATH with KerberosPassword into OutDirectory's tester.ccache,
    and runs curl with KRB5_CONFIG and KRB5CCNAME naming them. Binding port 88 there needs
    root (the .NET SDK container BL-342 measured in runs as root). Needs dotnet on PATH; the
    first run builds Run-KerberosTestKdc.cs, which takes a while.

.PARAMETER KerberosPassword
    The password of tester@SURL.TEST, which -KerberosTestKdc derives the user's keys from and
    curl's -u tester@SURL.TEST:<password> must give. Required with -KerberosTestKdc.

.PARAMETER KerberosServicePrincipal
    The service principals -KerberosTestKdc issues tickets for and writes to service.keytab,
    each as its components joined by /, e.g. 'HTTP/web.surl.test'. Repeatable. Default the
    four of ADR-0065: HTTP/web.surl.test, smtp/mail.surl.test, imap/mail.surl.test and
    pop/mail.surl.test.

.PARAMETER LdapKerberosAcceptor
    With -Ldap and -KerberosTestKdc, answer a GSS-SPNEGO bind whose SPNEGO NegTokenInit
    carries a Kerberos AP-REQ for real, through the C# file-based app Run-KerberosAcceptor.cs
    and the keys in service.keytab (BL-327, ADR-0072 Amendment 1): bindResponse success with
    an accept-completed negTokenResp as serverSaslCreds, holding the AP-REP when curl asked
    for mutual authentication, noted "= Kerberos accepted <client principal>, <conf|integ>"
    in transcript.txt. Every SASL-wrapped buffer after it is unwrapped instead of ending the
    connection - recorded as "> SASL-wrapped buffer ..." then "=   unwrapped (sealed|signed)
    to <hex>" - and answered like a plain message, each reply wrapped (sealed when curl asked
    for confidentiality) behind its four-byte length. A bind the acceptor refuses is noted
    and answered as -LdapReply says. WinLDAP names the service ldap/<host>:<port>, with the
    machine's own host name for localhost, so give that principal to -KerberosServicePrincipal.

    It also answers a SASL GSSAPI bind (RFC 4752, BL-342) whose credentials are a bare
    Kerberos InitialContextToken: noted "= Kerberos accepted ...", answered bindResponse
    saslBindInProgress (14) carrying the AP-REP when curl asked for mutual authentication,
    otherwise - and on the empty bind that follows an AP-REP - carrying the security-layer
    offer LdapGssapiSecurityLayers wrapped (RFC 4121, integrity only). The bind that answers
    it is unwrapped, noted "=   unwrapped (signed) to <hex>: layer 0x<nn>, max size <n>,
    authzid "<text>"", and answered success.

.PARAMETER LdapGssapiSecurityLayers
    The four bytes, in hex, a SASL GSSAPI bind's security-layer offer carries with
    -LdapKerberosAcceptor (RFC 4752 section 3.3): the bit mask of layers offered (01 none,
    02 integrity, 04 confidentiality) then the largest buffer the server receives, three
    bytes big-endian. Default 07100000: every layer, 1 MiB.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18081 -Response 'HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\nhello' -CurlArgs 'http://127.0.0.1:18081/a?b' -OutDirectory fixtures\default-get

    request.bin then holds
    GET /a?b HTTP/1.1\r\nHost: 127.0.0.1:18081\r\nUser-Agent: curl/8.21.0\r\nAccept: */*\r\n\r\n
    and stdout.bin holds hello.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18082 -ResponsesPerConnection 2 -Response 'HTTP/1.1 401 Unauthorized\r\nWWW-Authenticate: NTLM TlRMTVNTUAACAAAA...\r\nContent-Length: 0\r\n\r\n','HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok' -CurlArgs '-sS','--ntlm','-u','tester:secret','http://127.0.0.1:18082/x' -OutDirectory fixtures\ntlm

    Keeps curl's one connection open for NTLM's handshake: request-1.bin holds the
    request carrying the NEGOTIATE_MESSAGE, answered with the canned CHALLENGE_MESSAGE
    (give a whole one in place of the ... ), and request-2.bin the request carrying
    curl's AUTHENTICATE_MESSAGE, answered with the 200.

.EXAMPLE
    .\Record-CurlExchange.ps1 -NoServer -CurlArgs '-sS','-k','sftp://tester:secret@127.0.0.1:2222/home/tester/a.txt' -OutDirectory fixtures\sftp-get

    Runs curl against an sshd the caller already started on port 2222 and records only
    what curl printed and its exit code.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18025 -Smtp -SmtpReply 'RCPT=550 no such user' -CurlArgs '-sS','--mail-from','a@b','--mail-rcpt','c@d','-T','mail.txt','smtp://127.0.0.1:18025/' -OutDirectory fixtures\smtp-rcpt-refused

    Serves one SMTP session that refuses the recipient; transcript.txt shows EHLO,
    MAIL FROM, RCPT TO and the 550, and request.bin the lines curl sent.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18143 -Imap -CurlArgs '-sS','-u','u:p','imap://127.0.0.1:18143/INBOX;UID=1' -OutDirectory fixtures\imap-fetch

    Serves one IMAP session; transcript.txt shows CAPABILITY, AUTHENTICATE PLAIN, SELECT
    INBOX, UID FETCH 1 BODY[] and LOGOUT with their tagged replies, and stdout.bin the
    message curl printed.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18110 -Pop3 -CurlArgs '-sS','-u','u:p','pop3://127.0.0.1:18110/1' -OutDirectory fixtures\pop3-retr

    Serves one POP3 session; transcript.txt shows CAPA, AUTH PLAIN, RETR 1 with the
    dot-stuffed message and QUIT, and stdout.bin the message curl printed.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18628 -Raw -RawReplyFirst -RawReply '220 dict.example ready <auth.mime> <1.2@dict.example>\r\n','150 1 definitions retrieved\r\n151 "hello" test "Test dictionary"\r\nA greeting.\r\n.\r\n250 ok\r\n','221 bye\r\n' -CurlArgs '-sS','dict://127.0.0.1:18628/d:hello' -OutDirectory fixtures\dict-define

    Sends a DICT banner, then answers the burst curl sends (CLIENT libcurl 8.21.0,
    DEFINE ! hello and QUIT, all at once) with a definition and, after the next pause,
    221. request.bin holds curl's three lines and transcript.txt both directions.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18923 -Raw -LibcurlWebSocket -RawReply 'HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {WS_ACCEPT}\r\n\r\n' -CurlArgs 'ws://127.0.0.1:18923/chat','send:TEXT:hello' -OutDirectory fixtures\libcurl-ws-text

    The pinned libcurl upgrades to WebSocket and sends hello with curl_ws_send; request.bin
    ends with the masked text frame \x81\x85, its four-byte mask and the masked payload, and
    stdout.bin holds "perform: CURLcode 0 (No error)" and the send's line.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18554 -Raw -RawIdleMilliseconds 400 -LibcurlRtsp -RawReply 'RTSP/1.0 200 OK\r\nCSeq: {CSEQ}\r\n\r\n','RTSP/1.0 200 OK\r\nCSeq: {CSEQ}\r\nSession: 12345678\r\n\r\n','$\x00\x00\x04abcd','RTSP/1.0 200 OK\r\nCSeq: {CSEQ}\r\nSession: 12345678\r\n\r\n' -CurlArgs 'rtsp://127.0.0.1:18554/clip','OPTIONS','transport:RTP/AVP/TCP;unicast;interleaved=0-1','SETUP','RECEIVE','TEARDOWN' -OutDirectory fixtures\libcurl-rtsp

    The pinned libcurl sends OPTIONS, SETUP with the Transport header and, once the SETUP
    reply has named the session, TEARDOWN with Session: 12345678, all on one connection;
    request.bin holds the three requests, and stdout.bin a line per step, the RECEIVE line
    ending "interleaved 1 calls: 8 bytes "$\x00\x00\x04abcd"".

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18389 -Ldap -CurlTimeoutMilliseconds 20000 -LdapEntry 'dn: cn=alice,dc=example,dc=com\ncn: alice' -CurlArgs '-sS','-u','alice:secret','ldap://127.0.0.1:18389/dc=example,dc=com?cn?sub?(cn=a*)' -OutDirectory fixtures\ldap-search

    Answers curl's simple bind with success and its subtree search with the one entry;
    transcript.txt shows the bindRequest, the decoded searchRequest and the unbindRequest,
    and stdout.bin holds "DN: cn=alice,dc=example,dc=com\n\tcn: alice\n\n". Add
    -LdapReply 'BIND=49' to record a refused bind and the version 2 retry that follows it.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18069 -Tftp -TftpData 'hello\n' -CurlArgs '-sS','tftp://127.0.0.1:18069/file.txt' -OutDirectory fixtures\tftp-read

    Serves one TFTP read; transcript.txt shows curl's RRQ to port 18069, the server's
    replies from a port of its own and curl's ACKs, and stdout.bin holds hello.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18443 -QuicInitial -Curl C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe -CurlArgs '-sS','-k','--http3-only','--connect-timeout','3','https://127.0.0.1:18443/' -OutDirectory fixtures\quic-initial

    Records the Initial packets curl sends for HTTP/3 and decrypts them; clienthello.bin
    holds the TLS ClientHello and clienthello.txt its ALPN list (h3) and transport
    parameters, and curl's connect timeout is recorded in stderr.txt and exitcode.txt.

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18053 -DnsQuery -CurlEnvironment 'CURL_DNS_SERVER=127.0.0.1:18053' -CurlArgs '-sS','--connect-timeout','3','http://examplehost.example:18080/2102' -OutDirectory fixtures\dns-override

    Runs upstream test 2102's command with its CURL_DNS_SERVER; datagrams.bin is empty
    when the build ignores the variable, as release builds do (ADR-0123).

.EXAMPLE
    .\Record-CurlExchange.ps1 -Port 18080 -KerberosTestKdc -KerberosPassword 'surl-test-password' -KerberosServicePrincipal 'HTTP/web.surl.test' -Response 'HTTP/1.1 401 Unauthorized\r\nWWW-Authenticate: Negotiate\r\nContent-Length: 0\r\n\r\n' -CurlArgs '-sS','--negotiate','-u','tester@SURL.TEST:surl-test-password','--resolve','web.surl.test:18080:127.0.0.1','http://web.surl.test:18080/' -OutDirectory fixtures\negotiate-token

    Runs the test KDC while curl asks for http://web.surl.test:18080/; with BL-265's realm
    mapping, request.bin holds the Authorization: Negotiate header carrying curl's SPNEGO
    token, kdc.log its AS and TGS exchanges, and service.keytab the key that decrypts it.
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 65535)] [int] $Port = 0,
    [string[]] $Response = @('HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n'),
    [Parameter(Mandatory = $true)] [AllowEmptyString()] [string[]] $CurlArgs,
    [Parameter(Mandatory = $true)] [string] $OutDirectory,
    [ValidateRange(1, 1000)] [int] $Connections = 1,
    [ValidateRange(1, 1000)] [int] $ResponsesPerConnection = 1,
    [ValidateRange(0, 600000)] [int] $ResponseDelayMilliseconds = 0,
    [switch] $Reset,
    [ValidateRange(0, 600000)] [int] $HoldOpenMilliseconds = 0,
    [ValidateRange(-1, [int]::MaxValue)] [int] $RespondAfterBodyBytes = -1,
    [switch] $CloseUnread,
    [string] $InterimResponse = '',
    [string] $StandardInput = '',
    [string[]] $ConfigFile = @(),
    [switch] $Ftp,
    [string[]] $FtpReply = @(),
    [string] $FtpData = '',
    [ValidateRange(1, 600000)] [int] $FtpIdleMilliseconds = 5000,
    [ValidateRange(-1, [long]::MaxValue)] [long] $FtpMaxUploadBytes = -1,
    [ValidateSet('Close', 'Reset', 'Graceful')] [string] $FtpUploadCapClose = 'Close',
    [ValidateRange(-1, 600000)] [int] $FtpUploadLingerMilliseconds = 2000,
    [switch] $FtpProxyProtocol,
    [switch] $Smtp,
    [string[]] $SmtpReply = @(),
    [ValidateRange(1, 600000)] [int] $SmtpIdleMilliseconds = 5000,
    [ValidateRange(-1, [long]::MaxValue)] [long] $SmtpMaxMessageBytes = -1,
    [switch] $Imap,
    [string[]] $ImapReply = @(),
    [string] $ImapMessage = 'From: sender@example.com\r\nTo: recipient@example.com\r\nSubject: Recorded\r\n\r\nHello from the recorder.\r\n',
    [ValidateRange(1, 600000)] [int] $ImapIdleMilliseconds = 5000,
    [switch] $Pop3,
    [string[]] $Pop3Reply = @(),
    [string] $Pop3Message = 'From: sender@example.com\r\nTo: recipient@example.com\r\nSubject: Recorded\r\n\r\nHello from the recorder.\r\n.A line that starts with a dot.\r\n',
    [ValidateRange(1, 600000)] [int] $Pop3IdleMilliseconds = 5000,
    [string[]] $SaslChallenge = @(),
    [switch] $Raw,
    [string[]] $RawReply = @(),
    [switch] $RawReplyFirst,
    [ValidateRange(1, 600000)] [int] $RawIdleMilliseconds = 1000,
    [switch] $Ldap,
    [string[]] $LdapReply = @(),
    [string[]] $LdapEntry = @(),
    [ValidateRange(1, 600000)] [int] $LdapIdleMilliseconds = 5000,
    [ValidateRange(0, 3600000)] [int] $CurlTimeoutMilliseconds = 0,
    [switch] $Tftp,
    [string] $TftpData = '',
    [string] $TftpReply = '',
    [ValidateRange(1, 600000)] [int] $TftpIdleMilliseconds = 2000,
    [switch] $QuicInitial,
    [switch] $DnsQuery,
    [string[]] $CurlEnvironment = @(),
    [switch] $Tls,
    [string] $TlsRootCertificateFile,
    [ValidateSet('Tls12', 'Tls13', 'Tls12AndTls13')] [string] $TlsProtocol = 'Tls12',
    [switch] $TlsRenegotiationOff,
    [string[]] $TlsAlpn = @(),
    [switch] $TlsSrp,
    [string] $TlsSrpUser = 'jsmith',
    [string] $TlsSrpPassword = 'abc',
    [ValidatePattern('^([0-9A-Fa-f]{2})+$')] [string] $TlsSrpSalt = '000102030405060708090A0B0C0D0E0F',
    [ValidatePattern('^([0-9A-Fa-f]{2})+$')] [string] $TlsSrpRandom = '202122232425262728292A2B2C2D2E2F303132333435363738393A3B3C3D3E3F',
    [string] $Curl,
    [switch] $LibcurlWebSocket,
    [switch] $LibcurlRtsp,
    [string] $Libcurl,
    [System.Net.IPAddress] $ListenAddress = [System.Net.IPAddress]::Loopback,
    [string] $UnixSocket = '',
    [switch] $UnixSocketAbstract,
    [switch] $NoServer,
    [switch] $KerberosTestKdc,
    [string] $KerberosPassword,
    [string[]] $KerberosServicePrincipal = @('HTTP/web.surl.test', 'smtp/mail.surl.test', 'imap/mail.surl.test', 'pop/mail.surl.test'),
    [switch] $LdapKerberosAcceptor,
    [ValidatePattern('^[0-9A-Fa-f]{8}$')] [string] $LdapGssapiSecurityLayers = '07100000'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# powershell -File binds '-sS','http://...' as the one string "-sS,http://..."; only then
# is the invocation line empty, so only then is that string split back into its elements.
if ([string]::IsNullOrEmpty($MyInvocation.Line) -and $CurlArgs.Count -eq 1) { $CurlArgs = $CurlArgs[0].Split(',') }
if ($NoServer -and ($Ftp -or $Smtp -or $Imap -or $Pop3 -or $Raw -or $Ldap -or $Tftp -or $Tls)) { throw '-NoServer runs no server, so it cannot be combined with -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap, -Tftp or -Tls.' }
if (@($Ftp, $Smtp, $Imap, $Pop3, $Raw, $Ldap, $Tftp | Where-Object { $_ }).Count -gt 1) { throw '-Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap and -Tftp each serve a whole session; give one of them.' }
if ($Tftp -and $Tls) { throw '-Tftp serves plain UDP, so it cannot be combined with -Tls.' }
if ($QuicInitial -and ($Ftp -or $Smtp -or $Imap -or $Pop3 -or $Raw -or $Ldap -or $Tftp -or $Tls -or $NoServer -or $LibcurlWebSocket -or $LibcurlRtsp)) { throw '-QuicInitial records UDP datagrams for a curl it runs itself, so it cannot be combined with -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap, -Tftp, -Tls, -NoServer, -LibcurlWebSocket or -LibcurlRtsp.' }
if ($DnsQuery -and ($QuicInitial -or $Ftp -or $Smtp -or $Imap -or $Pop3 -or $Raw -or $Ldap -or $Tftp -or $Tls -or $NoServer -or $LibcurlWebSocket -or $LibcurlRtsp)) { throw '-DnsQuery records UDP datagrams for a curl it runs itself, so it cannot be combined with -QuicInitial, -Ftp, -Smtp, -Imap, -Pop3, -Raw, -Ldap, -Tftp, -Tls, -NoServer, -LibcurlWebSocket or -LibcurlRtsp.' }
foreach ($assignment in $CurlEnvironment) { if ($assignment.IndexOf('=') -lt 1) { throw "-CurlEnvironment takes NAME=value; '$assignment' is not one." } }
if ($TlsRenegotiationOff -and (-not $Tls -or $Ftp -or $Smtp -or $Imap -or $Pop3 -or $Ldap -or $Reset)) { throw '-TlsRenegotiationOff needs -Tls with no session mode but -Raw, and cannot be combined with -Reset.' }
# powershell -File binds 'h2,http/1.1' as one string, and a caller may give either form.
$TlsAlpn = @($TlsAlpn | ForEach-Object { $_.Split(',') } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($TlsAlpn.Count -gt 0 -and (-not $Tls -or $Ftp -or $Smtp -or $Imap -or $Pop3 -or $Ldap -or $Reset)) { throw '-TlsAlpn needs -Tls with no session mode but -Raw, and cannot be combined with -Reset.' }
if ($TlsSrp -and ($Tls -or $Ftp -or $Smtp -or $Imap -or $Pop3 -or $Ldap -or $Tftp -or $QuicInitial -or $DnsQuery -or $NoServer -or $Reset -or $UnixSocket)) { throw '-TlsSrp serves TLS-SRP itself, with no certificate, so it cannot be combined with -Tls, a session mode but -Raw, -NoServer, -Reset or -UnixSocket.' }
# All three are served by a TLS relay, which forwards the plaintext to the recorder's own server.
$useTlsRelay = $TlsRenegotiationOff -or $TlsAlpn.Count -gt 0 -or $TlsSrp
if ($UnixSocket -and ($NoServer -or $Smtp -or $Imap -or $Pop3 -or $Raw -or $Ldap -or $Tftp -or $QuicInitial -or $Reset -or $useTlsRelay)) { throw '-UnixSocket serves HTTP responses or, with -Ftp, the control connection of an FTP session (its data connections stay on loopback TCP), so it cannot be combined with -NoServer, -Smtp, -Imap, -Pop3, -Raw, -Ldap, -Tftp, -QuicInitial, -Reset, -TlsRenegotiationOff or -TlsAlpn.' }
if ($UnixSocket -and $null -eq ('System.Net.Sockets.UnixDomainSocketEndPoint' -as [type])) { throw '-UnixSocket needs PowerShell 7 or later: this .NET has no System.Net.Sockets.UnixDomainSocketEndPoint.' }
if ($UnixSocketAbstract -and -not $UnixSocket) { throw '-UnixSocketAbstract says how to read -UnixSocket, so it needs -UnixSocket.' }
$unixSocketFile = if ($UnixSocket -and -not $UnixSocketAbstract) { $UnixSocket } else { '' }
if ($unixSocketFile -and (Test-Path -LiteralPath $unixSocketFile)) { throw "-UnixSocket $UnixSocket exists already; the script creates the socket file and refuses to delete one it did not create." }
if (-not $NoServer -and -not $UnixSocket -and $Port -eq 0) { throw '-Port is required unless -NoServer is given: the URL in CurlArgs must name the port the server listens on.' }
if (-not $KerberosTestKdc -and ($PSBoundParameters.ContainsKey('KerberosPassword') -or $PSBoundParameters.ContainsKey('KerberosServicePrincipal'))) { throw '-KerberosPassword and -KerberosServicePrincipal configure the test KDC, so they need -KerberosTestKdc.' }
$isWindowsHost = [System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT
if ($KerberosTestKdc -and -not $isWindowsHost -and $null -eq (Get-Command kinit -ErrorAction SilentlyContinue)) { throw '-KerberosTestKdc outside Windows runs kinit for curl''s GSS-API credential cache, and there is no kinit on PATH.' }
if ($KerberosTestKdc -and [string]::IsNullOrEmpty($KerberosPassword)) { throw '-KerberosTestKdc needs -KerberosPassword, the password of tester@SURL.TEST that curl gives with -u.' }
if ($KerberosTestKdc -and @($KerberosServicePrincipal | Where-Object { $_ }).Count -eq 0) { throw '-KerberosTestKdc needs at least one -KerberosServicePrincipal.' }
if ($LdapKerberosAcceptor -and -not ($Ldap -and $KerberosTestKdc)) { throw '-LdapKerberosAcceptor answers -Ldap binds with the keys -KerberosTestKdc writes, so it needs both.' }
if (-not $LibcurlWebSocket -and -not $LibcurlRtsp -and $PSBoundParameters.ContainsKey('Libcurl')) { throw '-Libcurl names the library -LibcurlWebSocket or -LibcurlRtsp loads, so it needs one of them.' }
if ($LibcurlWebSocket -and $LibcurlRtsp) { throw '-LibcurlWebSocket and -LibcurlRtsp each run their own driver in place of curl; give one.' }
if ($LibcurlRtsp -and $PSBoundParameters.ContainsKey('Curl')) { throw '-LibcurlRtsp runs Run-LibcurlRtspScript.cs in place of curl, so it cannot be combined with -Curl; name the library with -Libcurl.' }
if ($LibcurlRtsp -and [System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) { throw '-LibcurlRtsp runs only on Windows: the Linux and macOS builds pinned in UpstreamCurlBuilds.json are static and carry no shared libcurl (ADR-0071 decision 10).' }
if ($LibcurlWebSocket -and $PSBoundParameters.ContainsKey('Curl')) { throw '-LibcurlWebSocket runs Run-LibcurlWebSocketScript.cs in place of curl, so it cannot be combined with -Curl; name the library with -Libcurl.' }
if ($LibcurlWebSocket -and [System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) { throw '-LibcurlWebSocket runs only on Windows: the Linux and macOS builds pinned in UpstreamCurlBuilds.json are static and carry no shared libcurl (ADR-0071 decision 10).' }

function Get-ReferenceCurlPath {
    $git = Get-Command git.exe -ErrorAction SilentlyContinue
    if ($null -ne $git) {
        # git.exe lives in <Git>\cmd or <Git>\bin; the reference curl in <Git>\mingw64\bin.
        $gitRoot = Split-Path (Split-Path $git.Source -Parent) -Parent
        $candidate = Join-Path $gitRoot 'mingw64\bin\curl.exe'
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    $candidate = Join-Path $env:ProgramFiles 'Git\mingw64\bin\curl.exe'
    if (Test-Path -LiteralPath $candidate) { return $candidate }
    throw 'The reference curl (Git for Windows mingw64\bin\curl.exe) was not found; pass -Curl.'
}

# Surl is measured against upstream curl and nothing else (ADR-0003). The Curl port reports
# upstream's own version number, so neither a name nor --version can tell the two apart;
# only the file can. UpstreamCurlBuilds.json pins every build by SHA-256.
# Each pin has a kind, curl (the default) or library: a pinned libcurl is never run as a curl,
# and a pinned curl.exe never loaded as the library (ADR-0071 decision 10).
function Assert-PinnedUpstreamCurl {
    param([string] $Path, [ValidateSet('curl', 'library')] [string] $Kind = 'curl')

    if ($Kind -eq 'library') {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "The libcurl to load, $Path, was not found." }
        $source = (Resolve-Path -LiteralPath $Path).ProviderPath
        $noun = 'upstream libcurl'
    } else {
        $command = Get-Command -Name $Path -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -eq $command) { throw "The curl to run, $Path, was not found." }
        $source = $command.Source
        $noun = 'upstream curl build'
    }
    $pins = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'UpstreamCurlBuilds.json')) | ConvertFrom-Json
    $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    $pinned = @($pins.builds | Where-Object {
        $kindProperty = $_.PSObject.Properties['kind']
        $pinKind = if ($null -eq $kindProperty) { 'curl' } else { $kindProperty.Value }
        # A pin may carry no sha256 of its own (the libtests pin lists one per program), and
        # strict mode throws on a missing property, so read it through PSObject.
        $sha256Property = $_.PSObject.Properties['sha256']
        $null -ne $sha256Property -and $sha256Property.Value -eq $hash -and $pinKind -eq $Kind
    })
    if ($pinned.Count -eq 0) {
        throw "$source (SHA-256 $hash) is not a pinned $noun. Surl is measured only against the builds in UpstreamCurlBuilds.json (ADR-0003); pinning another is a decision, and the Curl port is never one."
    }
    return $source
}

function ConvertFrom-EscapedResponse {
    param([string] $Text)
    $bytes = New-Object System.Collections.Generic.List[byte]
    $index = 0
    while ($index -lt $Text.Length) {
        $character = $Text[$index]
        if ($character -ne '\') {
            if ([int] $character -gt 255) { throw "Response character U+$(([int] $character).ToString('X4')) is not Latin-1." }
            $bytes.Add([byte] [int] $character)
            $index++
            continue
        }
        if ($index + 1 -ge $Text.Length) { throw 'Response ends with a lone backslash.' }
        $escape = $Text[$index + 1]
        switch -CaseSensitive ([string] $escape) {
            'r' { $bytes.Add(13); $index += 2 }
            'n' { $bytes.Add(10); $index += 2 }
            't' { $bytes.Add(9); $index += 2 }
            '0' { $bytes.Add(0); $index += 2 }
            '\' { $bytes.Add(92); $index += 2 }
            '"' { $bytes.Add(34); $index += 2 }
            "'" { $bytes.Add(39); $index += 2 }
            'x' {
                $hex = if ($index + 4 -le $Text.Length) { $Text.Substring($index + 2, 2) } else { '' }
                if ($hex -notmatch '^[0-9A-Fa-f]{2}$') { throw "Response has a malformed \x escape at index $index." }
                $bytes.Add([Convert]::ToByte($hex, 16))
                $index += 4
            }
            default { throw "Response has an unknown escape \$escape at index $index." }
        }
    }
    return , $bytes.ToArray()
}

function ConvertTo-CommandLineArgument {
    # Quotes one argument so CommandLineToArgvW (and the C runtime) reads it back unchanged.
    param([string] $Argument)
    if ($Argument.Length -gt 0 -and $Argument -notmatch '[\s"]') { return $Argument }
    $builder = New-Object System.Text.StringBuilder
    [void] $builder.Append('"')
    $backslashes = 0
    foreach ($character in $Argument.ToCharArray()) {
        if ($character -eq '\') { $backslashes++; continue }
        if ($character -eq '"') {
            [void] $builder.Append('\', 2 * $backslashes + 1)
        } elseif ($backslashes -gt 0) {
            [void] $builder.Append('\', $backslashes)
        }
        $backslashes = 0
        [void] $builder.Append($character)
    }
    if ($backslashes -gt 0) { [void] $builder.Append('\', 2 * $backslashes) }
    [void] $builder.Append('"')
    return $builder.ToString()
}

# The server runs in its own runspace so curl can run in this one. It returns one
# byte array per connection served.
$serveConnections = {
    param($Listener, $ResponseBytes, [int] $ConnectionCount, [int] $DelayMilliseconds, [bool] $ResetConnections, [int] $EarlyResponseBodyBytes, $TlsCertificate, [int] $HoldOpen, [int] $ServedTlsProtocols, [bool] $CloseEarly, [byte[]] $InterimBytes, [int] $RoundCount)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)

    function Test-RequestComplete {
        param([byte[]] $Received, [int] $Length)
        $text = $latin1.GetString($Received, 0, $Length)
        $headerEnd = $text.IndexOf("`r`n`r`n")
        if ($headerEnd -lt 0) { return $false }
        $bodyStart = $headerEnd + 4
        if ($EarlyResponseBodyBytes -ge 0) { return ($Length - $bodyStart) -ge $EarlyResponseBodyBytes }
        $headers = $text.Substring(0, $headerEnd)
        $contentLength = [regex]::Match($headers, '(?im)^Content-Length:[ \t]*(\d+)[ \t]*\r?$')
        if ($contentLength.Success) {
            return ($Length - $bodyStart) -ge [long] $contentLength.Groups[1].Value
        }
        if ($headers -match '(?im)^Transfer-Encoding:.*\bchunked\b') {
            $body = $text.Substring($bodyStart)
            return $body.StartsWith("0`r`n`r`n") -or $body.EndsWith("`r`n0`r`n`r`n")
        }
        return $true
    }

    $requests = New-Object System.Collections.Generic.List[object]
    for ($served = 0; $served -lt $ConnectionCount; $served++) {
        try {
            # -UnixSocket listens on a bare Socket; the accepted socket is wrapped in its stream.
            $client = if ($Listener -is [System.Net.Sockets.Socket]) { New-Object System.Net.Sockets.NetworkStream($Listener.Accept(), $true) } else { $Listener.AcceptTcpClient() }
        } catch {
            break  # The listener was stopped: curl exited without opening this connection.
        }
        if ($ResetConnections) {
            # A zero linger time makes Close send RST instead of FIN.
            $client.LingerState = New-Object System.Net.Sockets.LingerOption($true, 0)
            $client.Close()
            $requests.Add([byte[]] @())
            continue
        }
        try {
            $stream = if ($client -is [System.IO.Stream]) { $client } else { $client.GetStream() }
            if ($null -ne $TlsCertificate) {
                $stream = New-Object System.Net.Security.SslStream($stream, $false)
                $stream.ReadTimeout = 5000
                try {
                    $stream.AuthenticateAsServer($TlsCertificate, $false, [System.Security.Authentication.SslProtocols] $ServedTlsProtocols, $false)
                } catch {
                    # curl refused the certificate or hung up mid-handshake: nothing was sent.
                    $requests.Add([byte[]] @())
                    continue
                }
            }
            $buffer = New-Object byte[] 65536
            for ($round = 0; $round -lt $RoundCount; $round++) {
                $stream.ReadTimeout = if ($EarlyResponseBodyBytes -ge 0) { 5000 } else { 1000 }
                $received = New-Object System.IO.MemoryStream
                $interimSent = $null -eq $InterimBytes -or $InterimBytes.Length -eq 0 -or $EarlyResponseBodyBytes -ge 0
                while ($true) {
                    if (-not $interimSent -and $latin1.GetString($received.GetBuffer(), 0, [int] $received.Length).Contains("`r`n`r`n")) {
                        # The head has arrived: the interim response goes out before the body is waited for.
                        $stream.Write($InterimBytes, 0, $InterimBytes.Length)
                        $stream.Flush()
                        $interimSent = $true
                    }
                    if (Test-RequestComplete -Received $received.GetBuffer() -Length ([int] $received.Length)) { break }
                    try {
                        $count = $stream.Read($buffer, 0, $buffer.Length)
                    } catch [System.IO.IOException] {
                        break  # One second without a byte: take what arrived.
                    }
                    if ($count -le 0) { break }
                    $received.Write($buffer, 0, $count)
                }
                # A later round with nothing received: curl closed or is done with the connection.
                if ($round -gt 0 -and $received.Length -eq 0) { break }
                if ($DelayMilliseconds -gt 0) { [System.Threading.Thread]::Sleep($DelayMilliseconds) }
                [byte[]] $response = $ResponseBytes[[Math]::Min($served * $RoundCount + $round, $ResponseBytes.Count - 1)]
                try {
                    $stream.Write($response, 0, $response.Length)
                    $stream.Flush()
                } catch [System.IO.IOException] {
                    # curl already closed its end; the request is still worth recording.
                }
                if ($EarlyResponseBodyBytes -ge 0 -and -not $CloseEarly) {
                    # Answered mid-body: record whatever curl goes on sending until it stops.
                    $stream.ReadTimeout = 2000
                    while ($true) {
                        try {
                            $count = $stream.Read($buffer, 0, $buffer.Length)
                        } catch [System.IO.IOException] {
                            break
                        }
                        if ($count -le 0) { break }
                        $received.Write($buffer, 0, $count)
                    }
                }
                if ($HoldOpen -gt 0 -and $round -eq $RoundCount - 1) {
                    # Held open: wait for curl to hang up, recording what it still sends.
                    $stream.ReadTimeout = $HoldOpen
                    while ($true) {
                        try {
                            $count = $stream.Read($buffer, 0, $buffer.Length)
                        } catch [System.IO.IOException] {
                            break
                        }
                        if ($count -le 0) { break }
                        $received.Write($buffer, 0, $count)
                    }
                }
                $requests.Add($received.ToArray())
            }
        } finally {
            $client.Close()
        }
    }
    return , $requests.ToArray()
}

# Helpers the line-at-a-time sessions (-Ftp, -Smtp, -Imap and -Pop3) dot-source into their runspace.
# They pass as text, since a script block invoked in another runspace would run back in
# this one, which is busy waiting for curl. They read $TlsCertificate and $Overrides
# from the session that dot-sources them.
$sessionHelpers = {
    # Serves TLS 1.2 over $Stream with the throwaway certificate, as the server side.
    function Wrap-Tls {
        param($Stream)
        $secure = New-Object System.Net.Security.SslStream($Stream, $false)
        $secure.AuthenticateAsServer($TlsCertificate, $false, [System.Security.Authentication.SslProtocols]::Tls12, $false)
        return $secure
    }

    # Several overrides for one verb are used in turn; the last one repeats.
    function Get-Override {
        param([string] $Verb)
        $replies = $Overrides[$Verb]
        if ($replies.Count -gt 1) {
            $reply = $replies[0]
            $replies.RemoveAt(0)
            return $reply
        }
        return $replies[0]
    }
}

# The -Ftp server: one control connection, answered a line at a time, with a passive
# data listener for RETR, LIST, STOR and APPE. It returns the control bytes curl sent, as
# one array, writes the two-way transcript into $Transcript, and the bytes uploaded on
# STOR and APPE data connections into $UploadedData.
$serveFtpSession = {
    param($Listener, [hashtable] $Overrides, [byte[]] $DataBytes, [System.Text.StringBuilder] $Transcript, [System.IO.MemoryStream] $UploadedData, $TlsCertificate, [bool] $ImplicitTls, [int] $ControlIdleMilliseconds, [System.Net.IPAddress] $ListenAddress, [string] $SessionHelpers, [long] $MaxUploadBytes, [string] $UploadCapClose, [int] $UploadLingerMilliseconds, [bool] $ProxyProtocol)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    . ([scriptblock]::Create($SessionHelpers))
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $received = New-Object System.IO.MemoryStream
    $dataListener = New-Object System.Net.Sockets.TcpListener($ListenAddress, 0)
    $dataListener.Start()
    $dataPort = ([System.Net.IPEndPoint] $dataListener.LocalEndpoint).Port
    $restOffset = [long] 0
    # Set by EPRT or PORT: the address curl listens on, which the data connection then
    # dials instead of waiting on the passive listener.
    $activeEndPoint = $null
    # Set by PROT P, and by implicit TLS until a PROT C: data connections are TLS.
    $protectData = $ImplicitTls

    # Opens the data connection: dials curl's EPRT/PORT address in active mode, otherwise
    # accepts on the passive listener; either way wrapped in TLS once PROT P was accepted.
    function Open-DataConnection {
        param([string] $Verb, $ActiveEndPoint, [bool] $Protect)
        if ($null -ne $ActiveEndPoint) {
            $dataClient = New-Object System.Net.Sockets.TcpClient($ActiveEndPoint.AddressFamily)
            $dataClient.Connect($ActiveEndPoint)
        } else {
            $accept = $dataListener.AcceptTcpClientAsync()
            if (-not $accept.Wait(5000)) { throw "curl sent $Verb but opened no data connection within five seconds." }
            $dataClient = $accept.Result
        }
        $dataStream = $dataClient.GetStream()
        if ($ProxyProtocol -and $null -eq $ActiveEndPoint) { [void] (Read-ProxyLine -Socket $dataClient.Client -Connection 'data') }
        if ($Protect) { $dataStream = Wrap-Tls -Stream $dataStream }
        return @($dataClient, $dataStream)
    }

    # -FtpProxyProtocol: the PROXY line that starts a connection, read off the socket below
    # any TLS; it returns the line's bytes, empty when the first byte is not its 'P'.
    function Read-ProxyLine {
        param($Socket, [string] $Connection)
        $line = New-Object System.IO.MemoryStream
        $one = New-Object byte[] 1
        $Socket.ReceiveTimeout = 5000
        if ($Socket.Receive($one, 0, 1, [System.Net.Sockets.SocketFlags]::Peek) -eq 1 -and $one[0] -eq 80) {
            while ($Socket.Receive($one, 0, 1, [System.Net.Sockets.SocketFlags]::None) -eq 1) {
                $line.WriteByte($one[0])
                if ($one[0] -eq 10) { break }
            }
            [void] $Transcript.Append("= PROXY line on the $Connection connection: $($latin1.GetString($line.ToArray()).TrimEnd("`r", "`n"))`r`n")
        } else {
            [void] $Transcript.Append("= no PROXY line on the $Connection connection: first byte 0x$($one[0].ToString('X2'))`r`n")
        }
        $Socket.ReceiveTimeout = 0
        return , $line.ToArray()
    }

    # EPRT |1|127.0.0.1|5000| or PORT 127,0,0,1,19,136, as an IPEndPoint.
    function ConvertFrom-ActiveCommand {
        param([string] $Verb, [string] $Argument)
        if ($Verb -eq 'EPRT') {
            $fields = $Argument.Split($Argument[0])
            return New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Parse($fields[2]), [int] $fields[3])
        }
        $numbers = $Argument.Split(',')
        $activePort = [int] $numbers[4] * 256 + [int] $numbers[5]
        return New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Parse(($numbers[0..3] -join '.')), $activePort)
    }

    # After CCC's 2xx reply: end TLS on the control connection with close_notify, read the
    # one TLS record curl answers with (its own close_notify) off the plaintext stream, and
    # return that stream, over which the session then goes on in plaintext.
    function Clear-CommandChannel {
        param($Stream, $PlainStream)
        if ($Stream -isnot [System.Net.Security.SslStream]) { return $Stream }
        $Stream.ShutdownAsync().Wait()
        $PlainStream.ReadTimeout = 2000
        $header = New-Object byte[] 5
        $seen = 'no TLS record from curl within two seconds'
        try {
            $read = 0
            while ($read -lt 5) {
                $count = $PlainStream.Read($header, $read, 5 - $read)
                if ($count -le 0) { break }
                $read += $count
            }
            if ($read -eq 5) {
                $body = New-Object byte[] ($header[3] * 256 + $header[4])
                $read = 0
                while ($read -lt $body.Length) {
                    $count = $PlainStream.Read($body, $read, $body.Length - $read)
                    if ($count -le 0) { break }
                    $read += $count
                }
                $seen = "curl's TLS record of type $($header[0]) and $($body.Length) bytes read"
            }
        } catch [System.IO.IOException] {
        }
        $PlainStream.ReadTimeout = $ControlIdleMilliseconds
        [void] $Transcript.Append("= TLS ended on the control connection by CCC; $seen`r`n")
        return $PlainStream
    }

    # -FtpUploadCapClose Graceful: close_notify on a TLS data connection, FIN, then discard
    # what curl still sends, below any TLS, until curl closes, resets or the lingering time
    # passes (-1: no bound).
    function Close-DataConnectionGracefully {
        param($DataClient, $DataStream)
        if ($DataStream -is [System.Net.Security.SslStream]) { $DataStream.ShutdownAsync().Wait() }
        $socket = $DataClient.Client
        $socket.Shutdown([System.Net.Sockets.SocketShutdown]::Send)
        $socket.ReceiveTimeout = 5000
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        $discard = New-Object byte[] 65536
        $discarded = [long] 0
        $ending = 'the lingering time ran out'
        try {
            while ($UploadLingerMilliseconds -lt 0 -or $clock.ElapsedMilliseconds -lt $UploadLingerMilliseconds) {
                if ($UploadLingerMilliseconds -ge 0) { $socket.ReceiveTimeout = [int] [Math]::Max(1, $UploadLingerMilliseconds - $clock.ElapsedMilliseconds) }
                $count = $socket.Receive($discard)
                if ($count -le 0) { $ending = 'curl closed its end'; break }
                $discarded += $count
            }
        } catch [System.Net.Sockets.SocketException] {
            if ($_.Exception.SocketErrorCode -ne [System.Net.Sockets.SocketError]::TimedOut) { $ending = "the connection failed ($($_.Exception.SocketErrorCode))" }
        }
        [void] $Transcript.Append("= FIN sent on the data connection; $discarded bytes discarded in $($clock.ElapsedMilliseconds) ms until $ending`r`n")
    }

    function Send-Reply {
        param($Stream, [string] $Reply)
        $Reply = $Reply.Replace('{DATAPORT_HI}', [string] [Math]::Floor($dataPort / 256)).Replace('{DATAPORT_LO}', [string] ($dataPort % 256)).Replace('{DATAPORT}', [string] $dataPort)
        $bytes = $latin1.GetBytes($Reply + "`r`n")
        $Stream.Write($bytes, 0, $bytes.Length)
        $Stream.Flush()
        foreach ($line in ($Reply -split "`r`n")) { [void] $Transcript.Append("< $line`r`n") }
    }

    try {
        try {
            $client = if ($Listener -is [System.Net.Sockets.Socket]) { New-Object System.Net.Sockets.NetworkStream($Listener.Accept(), $true) } else { $Listener.AcceptTcpClient() }
        } catch {
            return , @(, $received.ToArray())
        }
        try {
            $stream = if ($client -is [System.IO.Stream]) { $client } else { $client.GetStream() }
            # The plaintext stream under any TLS, which CCC returns the control connection to.
            $plainStream = $stream
            if ($ProxyProtocol) {
                [byte[]] $header = Read-ProxyLine -Socket $client.Client -Connection 'control'
                $received.Write($header, 0, $header.Length)
            }
            if ($ImplicitTls) { $stream = Wrap-Tls -Stream $stream }
            $stream.ReadTimeout = $ControlIdleMilliseconds
            $greeting = if ($Overrides.ContainsKey('GREETING')) { Get-Override -Verb 'GREETING' } else { '220 Recorder ready' }
            Send-Reply -Stream $stream -Reply $greeting
            $line = New-Object System.IO.MemoryStream
            while ($true) {
                try {
                    $next = $stream.ReadByte()
                } catch [System.IO.IOException] {
                    break  # FtpIdleMilliseconds without a byte: curl is done with us.
                }
                if ($next -lt 0) { break }
                $received.WriteByte([byte] $next)
                $line.WriteByte([byte] $next)
                if ($next -ne 10) { continue }
                $command = $latin1.GetString($line.ToArray()).TrimEnd("`r", "`n")
                $line.SetLength(0)
                [void] $Transcript.Append("> $command`r`n")
                $verb = ($command -split ' ', 2)[0].ToUpperInvariant()
                $argument = if ($command.Contains(' ')) { ($command -split ' ', 2)[1] } else { '' }
                $override = if ($Overrides.ContainsKey($verb)) { Get-Override -Verb $verb } else { $null }
                # A transfer command's overridden 1xx reply replaces the preliminary reply
                # alone: the data connection is still used, as without an override.
                $preliminary = '150 Opening BINARY mode data connection'
                if ($null -ne $override -and @('RETR', 'LIST', 'NLST', 'MLSD', 'STOR', 'APPE') -contains $verb -and $override.StartsWith('1')) {
                    $preliminary = $override
                    $override = $null
                }
                if ($null -ne $override) {
                    if ($override -ceq 'CLOSE') { break }  # Hang up instead of replying.
                    Send-Reply -Stream $stream -Reply $override
                    if ($verb -eq 'QUIT') { break }
                    # A refused PROT leaves the data connections in plaintext.
                    if ($verb -eq 'PROT') { $protectData = $override.StartsWith('2') -and $argument -ceq 'P' }
                    if ($verb -eq 'AUTH' -and $override.StartsWith('234')) {
                        $stream = Wrap-Tls -Stream $stream
                        $stream.ReadTimeout = $ControlIdleMilliseconds
                        [void] $Transcript.Append("= TLS handshake completed on the control connection`r`n")
                    }
                    if ($verb -eq 'CCC' -and $override.StartsWith('2')) { $stream = Clear-CommandChannel -Stream $stream -PlainStream $plainStream }
                    continue
                }
                switch ($verb) {
                    'AUTH' {
                        Send-Reply -Stream $stream -Reply '234 AUTH accepted'
                        $stream = Wrap-Tls -Stream $stream
                        $stream.ReadTimeout = $ControlIdleMilliseconds
                        [void] $Transcript.Append("= TLS handshake completed on the control connection`r`n")
                    }
                    'PBSZ' { Send-Reply -Stream $stream -Reply '200 PBSZ=0' }
                    'CCC' {
                        Send-Reply -Stream $stream -Reply '200 Command channel cleared'
                        $stream = Clear-CommandChannel -Stream $stream -PlainStream $plainStream
                    }
                    'PROT' {
                        $protectData = $argument -ceq 'P'
                        Send-Reply -Stream $stream -Reply "200 Protection level set to $argument"
                    }
                    { $_ -eq 'EPRT' -or $_ -eq 'PORT' } {
                        $activeEndPoint = ConvertFrom-ActiveCommand -Verb $verb -Argument $argument
                        Send-Reply -Stream $stream -Reply "200 $verb command successful"
                    }
                    'USER' { Send-Reply -Stream $stream -Reply '331 Password required' }
                    'PASS' { Send-Reply -Stream $stream -Reply '230 Logged in' }
                    'PWD' { Send-Reply -Stream $stream -Reply '257 "/" is current directory' }
                    'CWD' { Send-Reply -Stream $stream -Reply '250 OK' }
                    'TYPE' { Send-Reply -Stream $stream -Reply '200 Type set' }
                    'SIZE' { Send-Reply -Stream $stream -Reply "213 $($DataBytes.Length)" }
                    'MDTM' { Send-Reply -Stream $stream -Reply '213 20260927123456' }
                    'REST' {
                        $restOffset = [long] ($command -split ' ', 2)[1]
                        Send-Reply -Stream $stream -Reply "350 Restarting at $restOffset"
                    }
                    'EPSV' { Send-Reply -Stream $stream -Reply "229 Entering Extended Passive Mode (|||$dataPort|)" }
                    'PASV' { Send-Reply -Stream $stream -Reply "227 Entering Passive Mode ($($ListenAddress.ToString().Replace('.', ',')),$([Math]::Floor($dataPort / 256)),$($dataPort % 256))" }
                    { $_ -eq 'RETR' -or $_ -eq 'LIST' -or $_ -eq 'NLST' -or $_ -eq 'MLSD' } {
                        Send-Reply -Stream $stream -Reply $preliminary
                        $dataClient, $dataStream = Open-DataConnection -Verb $verb -ActiveEndPoint $activeEndPoint -Protect $protectData
                        try {
                            $start = [int] [Math]::Max(0, [Math]::Min($restOffset, $DataBytes.Length))
                            $dataStream.Write($DataBytes, $start, $DataBytes.Length - $start)
                            $dataStream.Flush()
                            # A TLS data connection ends with close_notify, so curl reads a clean end.
                            if ($dataStream -is [System.Net.Security.SslStream]) { $dataStream.ShutdownAsync().Wait() }
                        } catch [System.IO.IOException] {
                            # curl closed the data connection early, as it does once a range is read.
                        } finally {
                            $dataClient.Close()
                        }
                        $done = if ($Overrides.ContainsKey('RETRDONE')) { Get-Override -Verb 'RETRDONE' } else { '226 Transfer complete' }
                        Send-Reply -Stream $stream -Reply $done
                    }
                    { $_ -eq 'STOR' -or $_ -eq 'APPE' } {
                        Send-Reply -Stream $stream -Reply $preliminary
                        $dataClient, $dataStream = Open-DataConnection -Verb $verb -ActiveEndPoint $activeEndPoint -Protect $protectData
                        $uploaded = New-Object System.IO.MemoryStream
                        try {
                            $dataStream.ReadTimeout = 5000
                            if ($MaxUploadBytes -lt 0) {
                                $dataStream.CopyTo($uploaded)
                            } else {
                                # Stop reading once the cap is reached and close the data
                                # connection under curl, as a server refusing an upload does.
                                $chunk = New-Object byte[] 65536
                                while ($uploaded.Length -lt $MaxUploadBytes) {
                                    $count = $dataStream.Read($chunk, 0, [int] [Math]::Min($chunk.Length, $MaxUploadBytes - $uploaded.Length))
                                    if ($count -le 0) { break }
                                    $uploaded.Write($chunk, 0, $count)
                                }
                                if ($UploadCapClose -eq 'Reset') {
                                    # A zero linger time makes Close send RST instead of FIN.
                                    $dataClient.LingerState = New-Object System.Net.Sockets.LingerOption($true, 0)
                                } elseif ($UploadCapClose -eq 'Graceful') {
                                    Close-DataConnectionGracefully -DataClient $dataClient -DataStream $dataStream
                                }
                            }
                        } catch [System.IO.IOException] {
                            # Five seconds without a byte, or a reset: keep what arrived.
                        } finally {
                            $dataClient.Close()
                        }
                        [byte[]] $uploadedBytes = $uploaded.ToArray()
                        $UploadedData.Write($uploadedBytes, 0, $uploadedBytes.Length)
                        [void] $Transcript.Append("= $($uploadedBytes.Length) bytes received on the data connection: $($latin1.GetString($uploadedBytes))`r`n")
                        $done = if ($Overrides.ContainsKey('STORDONE')) { Get-Override -Verb 'STORDONE' } else { '226 Transfer complete' }
                        Send-Reply -Stream $stream -Reply $done
                    }
                    'QUIT' { Send-Reply -Stream $stream -Reply '221 Bye'; break }
                    default { Send-Reply -Stream $stream -Reply '502 Command not implemented' }
                }
                if ($verb -eq 'QUIT') { break }
            }
        } catch [System.IO.IOException] {
            # curl closed the control connection mid-reply; what arrived is still recorded.
        } finally {
            $client.Close()
        }
    } finally {
        $dataListener.Stop()
    }
    return , @(, $received.ToArray())
}

# The -Smtp server: one connection, answered a line at a time, reading the message body
# after DATA up to its lone "." line. It returns every byte curl sent, as one array, and
# writes the two-way transcript into $Transcript.
$serveSmtpSession = {
    param($Listener, [hashtable] $Overrides, [System.Text.StringBuilder] $Transcript, $TlsCertificate, [bool] $ImplicitTls, [int] $IdleMilliseconds, [string] $SessionHelpers, [long] $MaxMessageBytes)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    . ([scriptblock]::Create($SessionHelpers))
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $received = New-Object System.IO.MemoryStream
    $script:lastLineBytes = 0

    function Send-Reply {
        param($Stream, [string] $Reply)
        $bytes = $latin1.GetBytes($Reply + "`r`n")
        $Stream.Write($bytes, 0, $bytes.Length)
        $Stream.Flush()
        foreach ($line in ($Reply -split "`r`n")) { [void] $Transcript.Append("< $line`r`n") }
    }

    # One line from curl, recorded, without its line ending; $null once curl hangs up or
    # stays silent for IdleMilliseconds. $script:lastLineBytes holds its length as sent.
    function Read-Line {
        param($Stream)
        $line = New-Object System.IO.MemoryStream
        $script:lastLineBytes = 0
        while ($true) {
            try {
                $next = $Stream.ReadByte()
            } catch [System.IO.IOException] {
                return $null
            }
            if ($next -lt 0) { return $null }
            $received.WriteByte([byte] $next)
            $line.WriteByte([byte] $next)
            if ($next -eq 10) { break }
        }
        $script:lastLineBytes = $line.Length
        $text = $latin1.GetString($line.ToArray()).TrimEnd("`r", "`n")
        [void] $Transcript.Append("> $text`r`n")
        return $text
    }

    function Get-EhloReply {
        param([bool] $Secure)
        $capabilities = @('250-localhost', '250-AUTH PLAIN LOGIN CRAM-MD5')
        # RFC 3207: STARTTLS is not offered again once the session is TLS.
        if (-not $Secure) { $capabilities += '250-STARTTLS' }
        $capabilities += @('250-SIZE 1000000', '250-8BITMIME', '250 SMTPUTF8')
        return $capabilities -join "`r`n"
    }

    # The 334 continuations each mechanism needs before 235; $false once curl hangs up.
    function Complete-Authentication {
        param($Stream, [string] $Argument)
        $mechanism = ($Argument -split ' ', 2)[0].ToUpperInvariant()
        $hasInitialResponse = $Argument.Contains(' ')
        if ($Overrides.ContainsKey("SASL:$mechanism")) {
            foreach ($scripted in $Overrides["SASL:$mechanism"]) {
                Send-Reply -Stream $Stream -Reply $scripted
                if (-not $scripted.StartsWith('334')) { return $true }
                if ($null -eq (Read-Line -Stream $Stream)) { return $false }
            }
            Send-Reply -Stream $Stream -Reply '235 Authentication successful'
            return $true
        }
        $challenges = switch ($mechanism) {
            'PLAIN' { if ($hasInitialResponse) { @() } else { @('334 ') } }
            'LOGIN' { if ($hasInitialResponse) { @('334 UGFzc3dvcmQ6') } else { @('334 VXNlcm5hbWU6', '334 UGFzc3dvcmQ6') } }
            'CRAM-MD5' { @('334 ' + [Convert]::ToBase64String($latin1.GetBytes('<1896.697170952@localhost>'))) }
            default { @() }
        }
        foreach ($challenge in $challenges) {
            Send-Reply -Stream $Stream -Reply $challenge
            if ($null -eq (Read-Line -Stream $Stream)) { return $false }
        }
        Send-Reply -Stream $Stream -Reply '235 Authentication successful'
        return $true
    }

    # The body after DATA's 354, up to and including the lone "." line, then the reply;
    # with MaxMessageBytes, the reply and a hang-up once the body read passes that many bytes.
    function Receive-MessageBody {
        param($Stream)
        $bodyBytes = [long] 0
        while ($true) {
            $bodyLine = Read-Line -Stream $Stream
            if ($null -eq $bodyLine) { return $false }
            if ($bodyLine -ceq '.') { break }
            $bodyBytes += $script:lastLineBytes
            if ($MaxMessageBytes -ge 0 -and $bodyBytes -gt $MaxMessageBytes) {
                $refusal = if ($Overrides.ContainsKey('DATADONE')) { Get-Override -Verb 'DATADONE' } else { '552 5.3.4 Message exceeds the size limit' }
                Send-Reply -Stream $Stream -Reply $refusal
                [void] $Transcript.Append("= stopped reading after $bodyBytes body bytes and closed`r`n")
                return $false
            }
        }
        $done = if ($Overrides.ContainsKey('DATADONE')) { Get-Override -Verb 'DATADONE' } else { '250 OK message accepted' }
        Send-Reply -Stream $Stream -Reply $done
        return $true
    }

    function Start-Tls {
        param($Stream)
        $secure = Wrap-Tls -Stream $Stream
        $secure.ReadTimeout = $IdleMilliseconds
        [void] $Transcript.Append("= TLS handshake completed on the control connection`r`n")
        return $secure
    }

    try {
        $client = $Listener.AcceptTcpClient()
    } catch {
        return , @(, $received.ToArray())
    }
    try {
        $stream = $client.GetStream()
        $secure = $ImplicitTls
        if ($ImplicitTls) { $stream = Wrap-Tls -Stream $stream }
        $stream.ReadTimeout = $IdleMilliseconds
        $greeting = if ($Overrides.ContainsKey('GREETING')) { Get-Override -Verb 'GREETING' } else { '220 localhost ESMTP' }
        Send-Reply -Stream $stream -Reply $greeting
        while ($true) {
            $command = Read-Line -Stream $stream
            if ($null -eq $command) { break }  # SmtpIdleMilliseconds without a byte, or curl hung up.
            $verb = ($command -split ' ', 2)[0].ToUpperInvariant()
            $argument = if ($command.Contains(' ')) { ($command -split ' ', 2)[1] } else { '' }
            if ($Overrides.ContainsKey($verb)) {
                $override = Get-Override -Verb $verb
                if ($override -ceq 'CLOSE') { break }  # Hang up instead of replying.
                Send-Reply -Stream $stream -Reply $override
                if ($verb -eq 'QUIT') { break }
                if ($verb -eq 'DATA' -and $override.StartsWith('354') -and -not (Receive-MessageBody -Stream $stream)) { break }
                if ($verb -eq 'STARTTLS' -and $override.StartsWith('220')) {
                    $stream = Start-Tls -Stream $stream
                    $secure = $true
                }
                continue
            }
            $continue = $true
            switch ($verb) {
                'EHLO' { Send-Reply -Stream $stream -Reply (Get-EhloReply -Secure $secure) }
                'HELO' { Send-Reply -Stream $stream -Reply '250 localhost' }
                'STARTTLS' {
                    Send-Reply -Stream $stream -Reply '220 Ready to start TLS'
                    $stream = Start-Tls -Stream $stream
                    $secure = $true
                }
                'AUTH' { $continue = Complete-Authentication -Stream $stream -Argument $argument }
                'MAIL' { Send-Reply -Stream $stream -Reply '250 OK' }
                'RCPT' { Send-Reply -Stream $stream -Reply '250 OK' }
                'DATA' {
                    Send-Reply -Stream $stream -Reply '354 End data with <CR><LF>.<CR><LF>'
                    $continue = Receive-MessageBody -Stream $stream
                }
                'VRFY' { Send-Reply -Stream $stream -Reply '250 Recorder <recorder@localhost>' }
                'EXPN' { Send-Reply -Stream $stream -Reply '250 Recorder <recorder@localhost>' }
                'HELP' { Send-Reply -Stream $stream -Reply '214 EHLO HELO STARTTLS AUTH MAIL RCPT DATA VRFY EXPN HELP NOOP RSET QUIT' }
                'NOOP' { Send-Reply -Stream $stream -Reply '250 OK' }
                'RSET' { Send-Reply -Stream $stream -Reply '250 OK' }
                'QUIT' { Send-Reply -Stream $stream -Reply '221 Bye'; $continue = $false }
                default { Send-Reply -Stream $stream -Reply '502 Command not implemented' }
            }
            if (-not $continue) { break }
        }
    } catch [System.IO.IOException] {
        # curl closed the connection mid-reply; what arrived is still recorded.
    } finally {
        $client.Close()
    }
    return , @(, $received.ToArray())
}

# The -Imap server: one connection, answered a tagged command at a time, with literals
# ({n}) read from curl after a "+" continuation and FETCH bodies sent as literals. It
# returns every byte curl sent, as one array, and writes the two-way transcript into
# $Transcript.
$serveImapSession = {
    param($Listener, [hashtable] $Overrides, [byte[]] $MessageBytes, [System.Text.StringBuilder] $Transcript, $TlsCertificate, [bool] $ImplicitTls, [int] $IdleMilliseconds, [string] $SessionHelpers)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    . ([scriptblock]::Create($SessionHelpers))
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $received = New-Object System.IO.MemoryStream

    function Send-Reply {
        param($Stream, [string] $Reply)
        $bytes = $latin1.GetBytes($Reply + "`r`n")
        $Stream.Write($bytes, 0, $bytes.Length)
        $Stream.Flush()
        foreach ($line in ($Reply -split "`r`n")) { [void] $Transcript.Append("< $line`r`n") }
    }

    # One line from curl, recorded, without its line ending; $null once curl hangs up or
    # stays silent for IdleMilliseconds.
    function Read-Line {
        param($Stream)
        $line = New-Object System.IO.MemoryStream
        while ($true) {
            try {
                $next = $Stream.ReadByte()
            } catch [System.IO.IOException] {
                return $null
            }
            if ($next -lt 0) { return $null }
            $received.WriteByte([byte] $next)
            $line.WriteByte([byte] $next)
            if ($next -eq 10) { break }
        }
        $text = $latin1.GetString($line.ToArray()).TrimEnd("`r", "`n")
        [void] $Transcript.Append("> $text`r`n")
        return $text
    }

    # One command from curl: a line and, while it ends in a literal {n} (RFC 3501 4.3),
    # the "+" continuation (none for a non-synchronizing {n+}), the n literal bytes and
    # the line that follows them. Returns the first line; $null once curl hangs up.
    function Read-Command {
        param($Stream)
        $first = Read-Line -Stream $Stream
        $line = $first
        while ($null -ne $line -and $line -match '\{(\d+)(\+?)\}$') {
            $length = [int] $Matches[1]
            if ($Matches[2] -ne '+') { Send-Reply -Stream $Stream -Reply '+ Ready for literal data' }
            $literal = New-Object byte[] $length
            $read = 0
            while ($read -lt $length) {
                try {
                    $count = $Stream.Read($literal, $read, $length - $read)
                } catch [System.IO.IOException] {
                    return $null
                }
                if ($count -le 0) { return $null }
                $read += $count
            }
            $received.Write($literal, 0, $length)
            $literalText = $latin1.GetString($literal)
            # A literal ending in CRLF adds no empty line of its own to the transcript.
            if ($literalText.EndsWith("`r`n")) { $literalText = $literalText.Substring(0, $literalText.Length - 2) }
            foreach ($literalLine in ($literalText -split "`r`n")) { [void] $Transcript.Append("> $literalLine`r`n") }
            $line = Read-Line -Stream $Stream
        }
        if ($null -eq $line) { return $null }
        return $first
    }

    # A reply for the command tagged $Tag: every line but the last sent as given, the
    # last with the tag in front.
    function Send-Tagged {
        param($Stream, [string] $Tag, [string] $Reply)
        $lines = @($Reply -split "`r`n")
        $lines[$lines.Count - 1] = "$Tag " + $lines[$lines.Count - 1]
        Send-Reply -Stream $Stream -Reply ($lines -join "`r`n")
    }

    function Get-CapabilityLine {
        param([bool] $Secure)
        # RFC 3501 6.2.1: STARTTLS is not offered again once the session is TLS.
        if ($Secure) { return '* CAPABILITY IMAP4rev1 AUTH=PLAIN AUTH=LOGIN' }
        return '* CAPABILITY IMAP4rev1 STARTTLS AUTH=PLAIN AUTH=LOGIN'
    }

    # The "+" continuations each mechanism needs before OK; $false once curl hangs up.
    function Complete-Authentication {
        param($Stream, [string] $Tag, [string] $Argument)
        $words = @($Argument -split ' ')
        $mechanism = $words[0].ToUpperInvariant()
        $hasInitialResponse = $words.Count -gt 1
        if ($Overrides.ContainsKey("SASL:$mechanism")) {
            foreach ($scripted in $Overrides["SASL:$mechanism"]) {
                if (-not $scripted.StartsWith('+')) {
                    Send-Tagged -Stream $Stream -Tag $Tag -Reply $scripted
                    return $true
                }
                Send-Reply -Stream $Stream -Reply $scripted
                if ($null -eq (Read-Line -Stream $Stream)) { return $false }
            }
            Send-Tagged -Stream $Stream -Tag $Tag -Reply 'OK Authenticated'
            return $true
        }
        $challenges = switch ($mechanism) {
            'PLAIN' { if ($hasInitialResponse) { @() } else { @('+ ') } }
            'LOGIN' { if ($hasInitialResponse) { @('+ UGFzc3dvcmQ6') } else { @('+ VXNlcm5hbWU6', '+ UGFzc3dvcmQ6') } }
            default { @() }
        }
        foreach ($challenge in $challenges) {
            Send-Reply -Stream $Stream -Reply $challenge
            if ($null -eq (Read-Line -Stream $Stream)) { return $false }
        }
        Send-Tagged -Stream $Stream -Tag $Tag -Reply 'OK Authenticated'
        return $true
    }

    # The untagged FETCH response carrying the message as a literal, then the OK.
    function Send-FetchReply {
        param($Stream, [string] $Tag, [string] $Verb, [string] $Argument)
        $fields = @($Argument -split ' ', 2)
        $sequence = ($fields[0] -split '[:,]')[0]
        if ($sequence -notmatch '^\d+$') { $sequence = '1' }
        $item = if ($fields.Count -gt 1) { $fields[1].Trim('(', ')') } else { 'BODY[]' }
        $uid = if ($Verb -eq 'UID FETCH') { "UID $sequence " } else { '' }
        $message = $latin1.GetString($MessageBytes)
        Send-Reply -Stream $Stream -Reply "* $sequence FETCH ($uid$item {$($MessageBytes.Length)}`r`n$message)"
        Send-Tagged -Stream $Stream -Tag $Tag -Reply 'OK FETCH completed'
    }

    function Start-Tls {
        param($Stream)
        $secure = Wrap-Tls -Stream $Stream
        $secure.ReadTimeout = $IdleMilliseconds
        [void] $Transcript.Append("= TLS handshake completed on the control connection`r`n")
        return $secure
    }

    try {
        $client = $Listener.AcceptTcpClient()
    } catch {
        return , @(, $received.ToArray())
    }
    try {
        $stream = $client.GetStream()
        $secure = $ImplicitTls
        if ($ImplicitTls) { $stream = Wrap-Tls -Stream $stream }
        $stream.ReadTimeout = $IdleMilliseconds
        $greeting = if ($Overrides.ContainsKey('GREETING')) { Get-Override -Verb 'GREETING' } else { '* OK [CAPABILITY IMAP4rev1 STARTTLS AUTH=PLAIN AUTH=LOGIN] ready' }
        Send-Reply -Stream $stream -Reply $greeting
        while ($true) {
            $command = Read-Command -Stream $stream
            if ($null -eq $command) { break }  # ImapIdleMilliseconds without a byte, or curl hung up.
            $words = @($command -split ' ', 3)
            $tag = $words[0]
            $verb = if ($words.Count -gt 1) { $words[1].ToUpperInvariant() } else { '' }
            $argument = if ($words.Count -gt 2) { $words[2] } else { '' }
            if ($verb -eq 'UID' -and $argument -ne '') {
                $uidWords = @($argument -split ' ', 2)
                $verb = 'UID ' + $uidWords[0].ToUpperInvariant()
                $argument = if ($uidWords.Count -gt 1) { $uidWords[1] } else { '' }
            }
            if ($Overrides.ContainsKey($verb)) {
                $override = Get-Override -Verb $verb
                if ($override -ceq 'CLOSE') { break }  # Hang up instead of replying.
                Send-Tagged -Stream $stream -Tag $tag -Reply $override
                if ($verb -eq 'LOGOUT') { break }
                if ($verb -eq 'STARTTLS' -and ($override -split "`r`n")[-1].StartsWith('OK')) {
                    $stream = Start-Tls -Stream $stream
                    $secure = $true
                }
                continue
            }
            $continue = $true
            switch ($verb) {
                'CAPABILITY' { Send-Tagged -Stream $stream -Tag $tag -Reply ((Get-CapabilityLine -Secure $secure) + "`r`nOK CAPABILITY completed") }
                'STARTTLS' {
                    Send-Tagged -Stream $stream -Tag $tag -Reply 'OK Begin TLS negotiation now'
                    $stream = Start-Tls -Stream $stream
                    $secure = $true
                }
                'LOGIN' { Send-Tagged -Stream $stream -Tag $tag -Reply 'OK LOGIN completed' }
                'AUTHENTICATE' { $continue = Complete-Authentication -Stream $stream -Tag $tag -Argument $argument }
                'SELECT' { Send-Tagged -Stream $stream -Tag $tag -Reply "* FLAGS (\Answered \Flagged \Deleted \Seen \Draft)`r`n* 2 EXISTS`r`n* 0 RECENT`r`n* OK [UIDVALIDITY 1] UIDs valid`r`n* OK [UIDNEXT 3] Predicted next UID`r`nOK [READ-WRITE] SELECT completed" }
                'EXAMINE' { Send-Tagged -Stream $stream -Tag $tag -Reply "* FLAGS (\Answered \Flagged \Deleted \Seen \Draft)`r`n* 2 EXISTS`r`n* 0 RECENT`r`n* OK [UIDVALIDITY 1] UIDs valid`r`n* OK [UIDNEXT 3] Predicted next UID`r`nOK [READ-ONLY] EXAMINE completed" }
                'FETCH' { Send-FetchReply -Stream $stream -Tag $tag -Verb $verb -Argument $argument }
                'UID FETCH' { Send-FetchReply -Stream $stream -Tag $tag -Verb $verb -Argument $argument }
                'LIST' { Send-Tagged -Stream $stream -Tag $tag -Reply "* LIST (\HasNoChildren) `"/`" INBOX`r`n* LIST (\HasNoChildren) `"/`" Sent`r`nOK LIST completed" }
                'SEARCH' { Send-Tagged -Stream $stream -Tag $tag -Reply "* SEARCH 1 2`r`nOK SEARCH completed" }
                'UID SEARCH' { Send-Tagged -Stream $stream -Tag $tag -Reply "* SEARCH 1 2`r`nOK SEARCH completed" }
                'APPEND' { Send-Tagged -Stream $stream -Tag $tag -Reply 'OK APPEND completed' }
                'NOOP' { Send-Tagged -Stream $stream -Tag $tag -Reply 'OK NOOP completed' }
                'LOGOUT' { Send-Tagged -Stream $stream -Tag $tag -Reply "* BYE Logging out`r`nOK LOGOUT completed"; $continue = $false }
                default { Send-Tagged -Stream $stream -Tag $tag -Reply 'BAD Command not recognized' }
            }
            if (-not $continue) { break }
        }
    } catch [System.IO.IOException] {
        # curl closed the connection mid-reply; what arrived is still recorded.
    } finally {
        $client.Close()
    }
    return , @(, $received.ToArray())
}

# The -Pop3 server: one connection, answered a line at a time, with multi-line replies
# ended by a lone "." and dot-stuffed. It returns every byte curl sent, as one array, and
# writes the two-way transcript into $Transcript.
$servePop3Session = {
    param($Listener, [hashtable] $Overrides, [byte[]] $MessageBytes, [System.Text.StringBuilder] $Transcript, $TlsCertificate, [bool] $ImplicitTls, [int] $IdleMilliseconds, [string] $SessionHelpers)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    . ([scriptblock]::Create($SessionHelpers))
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $received = New-Object System.IO.MemoryStream
    $messageSize = $MessageBytes.Length

    function Send-Reply {
        param($Stream, [string] $Reply)
        $bytes = $latin1.GetBytes($Reply + "`r`n")
        $Stream.Write($bytes, 0, $bytes.Length)
        $Stream.Flush()
        foreach ($line in ($Reply -split "`r`n")) { [void] $Transcript.Append("< $line`r`n") }
    }

    # One line from curl, recorded, without its line ending; $null once curl hangs up or
    # stays silent for IdleMilliseconds.
    function Read-Line {
        param($Stream)
        $line = New-Object System.IO.MemoryStream
        while ($true) {
            try {
                $next = $Stream.ReadByte()
            } catch [System.IO.IOException] {
                return $null
            }
            if ($next -lt 0) { return $null }
            $received.WriteByte([byte] $next)
            $line.WriteByte([byte] $next)
            if ($next -eq 10) { break }
        }
        $text = $latin1.GetString($line.ToArray()).TrimEnd("`r", "`n")
        [void] $Transcript.Append("> $text`r`n")
        return $text
    }

    # A multi-line reply (RFC 1939 3): the status line, each content line with a leading
    # "." doubled, then the lone "." that ends it.
    function Send-MultiLine {
        param($Stream, [string] $Status, [string[]] $Lines)
        $stuffed = @($Lines | ForEach-Object { if ($_.StartsWith('.')) { '.' + $_ } else { $_ } })
        Send-Reply -Stream $Stream -Reply ((@($Status) + $stuffed + '.') -join "`r`n")
    }

    # Pop3Message as lines, without the line ending of its last one.
    function Get-MessageLines {
        $text = $latin1.GetString($MessageBytes)
        if ($text.EndsWith("`r`n")) { $text = $text.Substring(0, $text.Length - 2) }
        if ($text.Length -eq 0) { return , @() }
        return , @($text -split "`r`n")
    }

    # TOP's lines: the headers, the blank line and the first $BodyLines body lines.
    function Get-TopLines {
        param([int] $BodyLines)
        $lines = Get-MessageLines
        $blank = [array]::IndexOf($lines, '')
        if ($blank -lt 0) { return , $lines }
        $last = [Math]::Min($lines.Count - 1, $blank + $BodyLines)
        return , @($lines[0..$last])
    }

    function Get-CapabilityLines {
        param([bool] $Secure)
        # RFC 2595 4: STLS is not offered again once the session is TLS.
        if ($Secure) { return , @('USER', 'SASL PLAIN LOGIN', 'TOP', 'UIDL') }
        return , @('USER', 'SASL PLAIN LOGIN', 'STLS', 'TOP', 'UIDL')
    }

    # The "+" continuations each mechanism needs before +OK; $false once curl hangs up.
    function Complete-Authentication {
        param($Stream, [string] $Argument)
        $words = @($Argument -split ' ')
        $mechanism = $words[0].ToUpperInvariant()
        $hasInitialResponse = $words.Count -gt 1
        if ($Overrides.ContainsKey("SASL:$mechanism")) {
            foreach ($scripted in $Overrides["SASL:$mechanism"]) {
                Send-Reply -Stream $Stream -Reply $scripted
                if (-not ($scripted -ceq '+' -or $scripted.StartsWith('+ '))) { return $true }
                if ($null -eq (Read-Line -Stream $Stream)) { return $false }
            }
            Send-Reply -Stream $Stream -Reply '+OK Authenticated'
            return $true
        }
        $challenges = switch ($mechanism) {
            'PLAIN' { if ($hasInitialResponse) { @() } else { @('+ ') } }
            'LOGIN' { if ($hasInitialResponse) { @('+ UGFzc3dvcmQ6') } else { @('+ VXNlcm5hbWU6', '+ UGFzc3dvcmQ6') } }
            default { @() }
        }
        foreach ($challenge in $challenges) {
            Send-Reply -Stream $Stream -Reply $challenge
            if ($null -eq (Read-Line -Stream $Stream)) { return $false }
        }
        Send-Reply -Stream $Stream -Reply '+OK Authenticated'
        return $true
    }

    function Start-Tls {
        param($Stream)
        $secure = Wrap-Tls -Stream $Stream
        $secure.ReadTimeout = $IdleMilliseconds
        [void] $Transcript.Append("= TLS handshake completed on the control connection`r`n")
        return $secure
    }

    try {
        $client = $Listener.AcceptTcpClient()
    } catch {
        return , @(, $received.ToArray())
    }
    try {
        $stream = $client.GetStream()
        $secure = $ImplicitTls
        if ($ImplicitTls) { $stream = Wrap-Tls -Stream $stream }
        $stream.ReadTimeout = $IdleMilliseconds
        $greeting = if ($Overrides.ContainsKey('GREETING')) { Get-Override -Verb 'GREETING' } else { '+OK POP3 ready <1896.697170952@localhost>' }
        Send-Reply -Stream $stream -Reply $greeting
        while ($true) {
            $command = Read-Line -Stream $stream
            if ($null -eq $command) { break }  # Pop3IdleMilliseconds without a byte, or curl hung up.
            $verb = ($command -split ' ', 2)[0].ToUpperInvariant()
            $argument = if ($command.Contains(' ')) { ($command -split ' ', 2)[1] } else { '' }
            $arguments = @($argument -split ' ' | Where-Object { $_ -ne '' })
            if ($Overrides.ContainsKey($verb)) {
                $override = Get-Override -Verb $verb
                if ($override -ceq 'CLOSE') { break }  # Hang up instead of replying.
                Send-Reply -Stream $stream -Reply $override
                if ($verb -eq 'QUIT') { break }
                if ($verb -eq 'STLS' -and $override.StartsWith('+OK')) {
                    $stream = Start-Tls -Stream $stream
                    $secure = $true
                }
                continue
            }
            $continue = $true
            switch ($verb) {
                'CAPA' { Send-MultiLine -Stream $stream -Status '+OK Capability list follows' -Lines (Get-CapabilityLines -Secure $secure) }
                'STLS' {
                    Send-Reply -Stream $stream -Reply '+OK Begin TLS negotiation'
                    $stream = Start-Tls -Stream $stream
                    $secure = $true
                }
                'USER' { Send-Reply -Stream $stream -Reply '+OK User accepted' }
                'PASS' { Send-Reply -Stream $stream -Reply '+OK Logged in' }
                'APOP' { Send-Reply -Stream $stream -Reply '+OK Logged in' }
                'AUTH' {
                    if ($arguments.Count -eq 0) {
                        Send-MultiLine -Stream $stream -Status '+OK SASL mechanisms follow' -Lines @('PLAIN', 'LOGIN')
                    } else {
                        $continue = Complete-Authentication -Stream $stream -Argument $argument
                    }
                }
                'STAT' { Send-Reply -Stream $stream -Reply "+OK 2 $(2 * $messageSize)" }
                'LIST' {
                    if ($arguments.Count -gt 0) {
                        Send-Reply -Stream $stream -Reply "+OK $($arguments[0]) $messageSize"
                    } else {
                        Send-MultiLine -Stream $stream -Status "+OK 2 messages ($(2 * $messageSize) octets)" -Lines @("1 $messageSize", "2 $messageSize")
                    }
                }
                'RETR' { Send-MultiLine -Stream $stream -Status "+OK $messageSize octets" -Lines (Get-MessageLines) }
                'TOP' {
                    $bodyLines = 0
                    if ($arguments.Count -gt 1) { [void] [int]::TryParse($arguments[1], [ref] $bodyLines) }
                    Send-MultiLine -Stream $stream -Status '+OK Top of message follows' -Lines (Get-TopLines -BodyLines $bodyLines)
                }
                'UIDL' {
                    if ($arguments.Count -gt 0) {
                        Send-Reply -Stream $stream -Reply "+OK $($arguments[0]) uid-$($arguments[0])"
                    } else {
                        Send-MultiLine -Stream $stream -Status '+OK Unique-ID listing follows' -Lines @('1 uid-1', '2 uid-2')
                    }
                }
                'DELE' { Send-Reply -Stream $stream -Reply '+OK Message deleted' }
                'RSET' { Send-Reply -Stream $stream -Reply '+OK' }
                'NOOP' { Send-Reply -Stream $stream -Reply '+OK' }
                'QUIT' { Send-Reply -Stream $stream -Reply '+OK Bye'; $continue = $false }
                default { Send-Reply -Stream $stream -Reply '-ERR Command not recognized' }
            }
            if (-not $continue) { break }
        }
    } catch [System.IO.IOException] {
        # curl closed the connection mid-reply; what arrived is still recorded.
    } finally {
        $client.Close()
    }
    return , @(, $received.ToArray())
}

# The -Raw server: one TCP connection, plain or (with a certificate) TLS, answered burst by
# burst from a script of replies. A burst ends when curl pauses for IdleMilliseconds or
# closes its end. It returns every byte curl sent, decrypted, as one array, and writes the
# two-way transcript into $Transcript.
$serveRawSession = {
    param($Listener, $Replies, [System.Text.StringBuilder] $Transcript, [bool] $ReplyFirst, [int] $IdleMilliseconds, $TlsCertificate)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $received = New-Object System.IO.MemoryStream
    # Over TLS the socket cannot say whether decrypted bytes are waiting, so a burst ends
    # when a read has not completed within IdleMilliseconds; that read stays pending and
    # is the first one the next burst waits on.
    $tlsRead = @{ Stream = $null; Buffer = (New-Object byte[] 65536); Pending = $null }

    # One transcript line per LF-ended piece of Bytes; the closing CRLF is left out and
    # any other byte outside printable ASCII is written \xHH.
    function Add-TranscriptBurst {
        param([string] $Prefix, [byte[]] $Bytes)
        $line = New-Object System.Text.StringBuilder
        for ($index = 0; $index -lt $Bytes.Length; $index++) {
            $byte = $Bytes[$index]
            if ($byte -eq 13 -and $index + 1 -lt $Bytes.Length -and $Bytes[$index + 1] -eq 10) {
                [void] $Transcript.Append("$Prefix$line`r`n")
                [void] $line.Clear()
                $index++
                continue
            }
            if ($byte -eq 92) { [void] $line.Append('\') }
            elseif ($byte -ge 32 -and $byte -le 126) { [void] $line.Append([char] $byte) }
            else { [void] $line.Append('\x' + $byte.ToString('X2')) }
            if ($byte -eq 10) {
                [void] $Transcript.Append("$Prefix$line`r`n")
                [void] $line.Clear()
            }
        }
        if ($line.Length -gt 0) { [void] $Transcript.Append("$Prefix$line`r`n") }
    }

    # Reads into $Burst until curl pauses for IdleMilliseconds; $true once curl hung up.
    function Read-SocketBurst {
        param($Socket, [System.IO.MemoryStream] $Burst)
        $buffer = New-Object byte[] 65536
        while ($Socket.Poll($IdleMilliseconds * 1000, [System.Net.Sockets.SelectMode]::SelectRead)) {
            try {
                $count = $Socket.Receive($buffer)
            } catch [System.Net.Sockets.SocketException] {
                $count = 0  # A reset: curl is gone.
            }
            if ($count -le 0) { return $true }
            $Burst.Write($buffer, 0, $count)
        }
        return $false
    }

    # The TLS form of Read-SocketBurst: the decrypted bytes, read from $tlsRead.Stream.
    function Read-TlsBurst {
        param([System.IO.MemoryStream] $Burst)
        while ($true) {
            if ($null -eq $tlsRead.Pending) { $tlsRead.Pending = $tlsRead.Stream.ReadAsync($tlsRead.Buffer, 0, $tlsRead.Buffer.Length) }
            try {
                if (-not $tlsRead.Pending.Wait($IdleMilliseconds)) { return $false }
                $count = $tlsRead.Pending.Result
            } catch {
                $count = 0  # A reset or a broken TLS record: curl is gone.
            }
            $tlsRead.Pending = $null
            if ($count -le 0) { return $true }
            $Burst.Write($tlsRead.Buffer, 0, $count)
        }
    }

    # What curl sends until it pauses for IdleMilliseconds, recorded; Closed says whether
    # curl hung up.
    function Read-Burst {
        param($Socket)
        $burst = New-Object System.IO.MemoryStream
        $closed = if ($null -ne $tlsRead.Stream) { Read-TlsBurst -Burst $burst } else { Read-SocketBurst -Socket $Socket -Burst $burst }
        [byte[]] $bytes = $burst.ToArray()
        $received.Write($bytes, 0, $bytes.Length)
        if ($bytes.Length -gt 0) { Add-TranscriptBurst -Prefix '> ' -Bytes $bytes }
        if ($closed) { [void] $Transcript.Append("= curl closed the connection`r`n") }
        return $closed
    }

    # A reply's {WS_ACCEPT}, replaced with the RFC 6455 section 4.2.2 accept value of the
    # last Sec-WebSocket-Key curl sent so far: base64(SHA-1(key + the protocol's GUID)).
    function Resolve-WebSocketAccept {
        param([byte[]] $Reply)
        $latin1 = [System.Text.Encoding]::GetEncoding(28591)
        $text = $latin1.GetString($Reply)
        if (-not $text.Contains('{WS_ACCEPT}')) { return , $Reply }
        $keys = [regex]::Matches($latin1.GetString($received.ToArray()), '(?im)^Sec-WebSocket-Key:[ \t]*([^\r\n]*?)[ \t]*\r?$')
        $key = if ($keys.Count -gt 0) { $keys[$keys.Count - 1].Groups[1].Value } else { '' }
        $sha1 = [System.Security.Cryptography.SHA1]::Create()
        try {
            $accept = [System.Convert]::ToBase64String($sha1.ComputeHash([System.Text.Encoding]::ASCII.GetBytes($key + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11')))
        } finally {
            $sha1.Dispose()
        }
        return , $latin1.GetBytes($text.Replace('{WS_ACCEPT}', $accept))
    }

    # A reply's {CSEQ}, replaced with the value of the last CSeq field curl sent so far
    # (RFC 2326 section 12.17), so an RTSP response echoes the request it answers.
    function Resolve-RtspCSeq {
        param([byte[]] $Reply)
        $latin1 = [System.Text.Encoding]::GetEncoding(28591)
        $text = $latin1.GetString($Reply)
        if (-not $text.Contains('{CSEQ}')) { return , $Reply }
        $fields = [regex]::Matches($latin1.GetString($received.ToArray()), '(?im)^CSeq:[ \t]*([^\r\n]*?)[ \t]*\r?$')
        $cseq = if ($fields.Count -gt 0) { $fields[$fields.Count - 1].Groups[1].Value } else { '' }
        return , $latin1.GetBytes($text.Replace('{CSEQ}', $cseq))
    }

    # Sends one reply; $false once curl has hung up and it could not be sent.
    function Send-RawReply {
        param($Socket, [byte[]] $Reply)
        $Reply = Resolve-WebSocketAccept -Reply $Reply
        $Reply = Resolve-RtspCSeq -Reply $Reply
        try {
            if ($null -ne $tlsRead.Stream) {
                $tlsRead.Stream.Write($Reply, 0, $Reply.Length)
                $tlsRead.Stream.Flush()
            } else {
                [void] $Socket.Send($Reply)
            }
        } catch [System.Net.Sockets.SocketException], [System.IO.IOException] {
            return $false
        }
        Add-TranscriptBurst -Prefix '< ' -Bytes $Reply
        return $true
    }

    try {
        $client = $Listener.AcceptTcpClient()
    } catch {
        return , @(, $received.ToArray())  # The listener was stopped: curl never connected.
    }
    try {
        $socket = $client.Client
        if ($null -ne $TlsCertificate) {
            $secure = New-Object System.Net.Security.SslStream($client.GetStream(), $false)
            try {
                $secure.AuthenticateAsServer($TlsCertificate, $false, [System.Security.Authentication.SslProtocols]::Tls12, $false)
            } catch {
                # curl refused the certificate or hung up mid-handshake: nothing was sent.
                return , @(, $received.ToArray())
            }
            $tlsRead.Stream = $secure
            [void] $Transcript.Append("= TLS handshake completed`r`n")
        }
        $nextReply = 0
        if ($ReplyFirst -and $Replies.Count -gt 0) {
            [void] (Send-RawReply -Socket $socket -Reply $Replies[0])
            $nextReply = 1
        }
        $curlClosed = $false
        while ($true) {
            $curlClosed = Read-Burst -Socket $socket
            if ($curlClosed) { break }
            if ($nextReply -ge $Replies.Count) { break }  # Last reply sent and curl went idle.
            if (-not (Send-RawReply -Socket $socket -Reply $Replies[$nextReply])) { break }
            $nextReply++
        }
        if ($null -ne $tlsRead.Stream -and -not $curlClosed) {
            # A TLS close_notify ahead of the FIN, so curl sees the close as the end of the reply.
            try { $tlsRead.Stream.ShutdownAsync().Wait() } catch { }
        }
    } finally {
        $client.Close()
    }
    return , @(, $received.ToArray())
}

# The -Ldap server: LDAPv3 (RFC 4511) over TCP, plain or (with a certificate) implicit TLS,
# one connection after another until the listener is stopped. Each BER message curl sends is
# read whole, recorded, decoded into one transcript line and answered by its operation, with
# curl's message ID echoed. It returns every byte curl sent, decrypted, as one array.
$serveLdapSession = {
    param($Listener, $Overrides, $Entries, [System.Text.StringBuilder] $Transcript, $TlsCertificate, [bool] $ImplicitTls, [int] $IdleMilliseconds, $KerberosAcceptor, [string] $GssapiSecurityLayers)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $received = New-Object System.IO.MemoryStream
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    $replyCounts = @{}

    # -LdapKerberosAcceptor: one request line to Run-KerberosAcceptor.cs, its answer line split
    # into words ('ok', then its fields, or 'refused', then the reason).
    function Invoke-KerberosAcceptor {
        param([string] $Request)
        $KerberosAcceptor.StandardInput.WriteLine($Request)
        $KerberosAcceptor.StandardInput.Flush()
        return , ($KerberosAcceptor.StandardOutput.ReadLine().Split([char] ' '))
    }

    # A GSS-SPNEGO bind holding a SPNEGO InitialContextToken, answered by the acceptor: the
    # bindResponse success carrying its negTokenResp, or $null when it refused.
    function Get-KerberosBindReply {
        param([long] $MessageId, [string] $Summary)
        if ($Summary -match '^bindRequest .* sasl GSSAPI( credentials ([0-9A-F]*)| no credentials)$') { return Get-GssapiBindReply -MessageId $MessageId -Token $(if ($Matches[2]) { $Matches[2] } else { '' }) }
        if ($Summary -notmatch '^bindRequest .* sasl GSS-SPNEGO credentials (60[0-9A-F]+)$') { return $null }
        $answer = Invoke-KerberosAcceptor -Request ('spnego ' + $Matches[1])
        if ($answer[0] -ne 'ok') {
            [void] $Transcript.Append("= Kerberos refused: $($answer[1..($answer.Count - 1)] -join ' ')`r`n")
            return $null
        }
        [void] $Transcript.Append("= Kerberos accepted $($answer[3]), $($answer[2])`r`n")
        $credentials = ConvertTo-BerElement -Tag 0x87 -Contents (ConvertFrom-HexText -Hex $answer[1])
        return , (ConvertTo-LdapResponse -MessageId $MessageId -Tag 0x61 -Code 0 -Diagnostic '' -Extra $credentials -MatchedDn (New-Object byte[] 0))
    }

    # A SASL GSSAPI bind (RFC 4752): the first carries the InitialContextToken, the next (after
    # an AP-REP) is empty, and the last answers the security-layer offer; $gssapi.Stage says
    # which is due. $null hands a bind the acceptor refused to -LdapReply.
    function Get-GssapiBindReply {
        param([long] $MessageId, [string] $Token)
        $saslInProgress = { param($Credentials) , (ConvertTo-LdapResponse -MessageId $MessageId -Tag 0x61 -Code 14 -Diagnostic '' -Extra (ConvertTo-BerElement -Tag 0x87 -Contents $Credentials) -MatchedDn (New-Object byte[] 0)) }
        $offer = { , (ConvertFrom-HexText -Hex (Invoke-KerberosAcceptor -Request ('sign ' + $GssapiSecurityLayers.ToUpperInvariant()))[1]) }
        if ($gssapi.Stage -eq 'offer' -and $Token -eq '') {
            $gssapi.Stage = 'answer'
            return & $saslInProgress (& $offer)
        }
        if ($gssapi.Stage -eq 'answer') {
            $gssapi.Stage = ''
            $answer = Invoke-KerberosAcceptor -Request ('unwrap ' + $Token)
            if ($answer[0] -ne 'ok') { [void] $Transcript.Append("= Kerberos refused the security-layer answer`r`n"); return $null }
            $layer = ConvertFrom-HexText -Hex $answer[1]
            $size = if ($layer.Length -ge 4) { ($layer[1] -shl 16) -bor ($layer[2] -shl 8) -bor $layer[3] } else { -1 }
            $authzid = if ($layer.Length -gt 4) { $utf8.GetString($layer, 4, $layer.Length - 4) } else { '' }
            [void] $Transcript.Append("=   unwrapped ($($answer[2])) to $($answer[1]): layer 0x$(if ($layer.Length) { $layer[0].ToString('X2') }), max size $size, authzid `"$authzid`"`r`n")
            return , (ConvertTo-LdapResponse -MessageId $MessageId -Tag 0x61 -Code 0 -Diagnostic '' -Extra (New-Object byte[] 0) -MatchedDn (New-Object byte[] 0))
        }
        if ($Token -notmatch '^60') { return $null }
        $answer = Invoke-KerberosAcceptor -Request ('gssapi ' + $Token)
        if ($answer[0] -ne 'ok') {
            [void] $Transcript.Append("= Kerberos refused: $($answer[1..($answer.Count - 1)] -join ' ')`r`n")
            return $null
        }
        [void] $Transcript.Append("= Kerberos accepted $($answer[3]), $($answer[2])$(if ($answer[1] -ne '-') { ', mutual' })`r`n")
        if ($answer[1] -ne '-') {
            $gssapi.Stage = 'offer'
            return & $saslInProgress (ConvertFrom-HexText -Hex $answer[1])
        }
        $gssapi.Stage = 'answer'
        return & $saslInProgress (& $offer)
    }
    $gssapi = @{ Stage = '' }

    function Read-Exactly {
        param($Stream, [int] $Count)
        $buffer = New-Object byte[] $Count
        $offset = 0
        while ($offset -lt $Count) {
            $read = $Stream.Read($buffer, $offset, $Count - $offset)
            if ($read -le 0) { return $null }
            $offset += $read
        }
        return , $buffer
    }

    # One whole BER element from the stream (tag, length and contents), or $null once curl
    # hung up or went idle.
    function Read-LdapMessage {
        param($Stream)
        try {
            $head = Read-Exactly -Stream $Stream -Count 2
            if ($null -eq $head) { return $null }
            if ($head[0] -ne 0x30) {
                # Not an LDAPMessage: a SASL security layer buffer (RFC 4422 section 3.7), a
                # four-byte big-endian length and that many protected bytes.
                $rest = Read-Exactly -Stream $Stream -Count 2
                if ($null -eq $rest) { return $null }
                $length = ((([int] $head[0] * 256) + $head[1]) * 256 + $rest[0]) * 256 + $rest[1]
                $contents = Read-Exactly -Stream $Stream -Count ([math]::Min($length, 1048576))
                if ($null -eq $contents) { return $null }
                return , (Join-Bytes @($head, $rest, $contents))
            }
            $lengthBytes = New-Object System.Collections.Generic.List[byte]
            $lengthBytes.Add($head[1])
            $length = [int] $head[1]
            if ($head[1] -ge 0x80) {
                $more = Read-Exactly -Stream $Stream -Count ($head[1] -band 0x7F)
                if ($null -eq $more) { return $null }
                $length = 0
                foreach ($byte in $more) { $lengthBytes.Add($byte); $length = $length * 256 + $byte }
            }
            $contents = Read-Exactly -Stream $Stream -Count $length
            if ($null -eq $contents) { return $null }
        } catch [System.IO.IOException] {
            return $null
        }
        $message = New-Object System.IO.MemoryStream
        $message.WriteByte($head[0])
        $message.Write($lengthBytes.ToArray(), 0, $lengthBytes.Count)
        $message.Write($contents, 0, $contents.Length)
        return , $message.ToArray()
    }

    # The elements inside Bytes[Start, Start + Count), each as Tag, Start (of its contents)
    # and Length.
    function Get-BerElements {
        param([byte[]] $Bytes, [int] $Start, [int] $Count)
        $elements = New-Object System.Collections.Generic.List[object]
        $index = $Start
        while ($index -lt $Start + $Count) {
            $tag = $Bytes[$index]
            $length = [int] $Bytes[$index + 1]
            $index += 2
            if ($length -ge 0x80) {
                $lengthOctets = $length -band 0x7F
                $length = 0
                for ($octet = 0; $octet -lt $lengthOctets; $octet++) { $length = $length * 256 + $Bytes[$index + $octet] }
                $index += $lengthOctets
            }
            $elements.Add([pscustomobject] @{ Tag = $tag; Start = $index; Length = $length })
            $index += $length
        }
        return , $elements
    }

    function Get-BerInteger {
        param([byte[]] $Bytes, $Element)
        $value = [long] 0
        for ($index = 0; $index -lt $Element.Length; $index++) {
            $byte = $Bytes[$Element.Start + $index]
            if ($index -eq 0 -and $byte -ge 0x80) { $value = -1 }
            $value = $value * 256 + $byte
        }
        return $value
    }

    function Get-BerText {
        param([byte[]] $Bytes, $Element)
        return $utf8.GetString($Bytes, $Element.Start, $Element.Length)
    }

    function Get-BerHex {
        param([byte[]] $Bytes, [int] $Start, [int] $Count)
        if ($Count -le 0) { return '' }
        return [System.BitConverter]::ToString($Bytes, $Start, $Count).Replace('-', '')
    }

    # An RFC 4511 section 4.5.1 Filter as its RFC 4515 string.
    function ConvertTo-FilterText {
        param([byte[]] $Bytes, $Element)
        $inner = Get-BerElements -Bytes $Bytes -Start $Element.Start -Count $Element.Length
        switch ($Element.Tag) {
            0xA0 { return '(&' + (($inner | ForEach-Object { ConvertTo-FilterText -Bytes $Bytes -Element $_ }) -join '') + ')' }
            0xA1 { return '(|' + (($inner | ForEach-Object { ConvertTo-FilterText -Bytes $Bytes -Element $_ }) -join '') + ')' }
            0xA2 { return '(!' + (ConvertTo-FilterText -Bytes $Bytes -Element (Get-BerElements -Bytes $Bytes -Start $Element.Start -Count $Element.Length)[0]) + ')' }
            0xA3 { return '(' + (Get-BerText $Bytes $inner[0]) + '=' + (Get-BerText $Bytes $inner[1]) + ')' }
            0xA5 { return '(' + (Get-BerText $Bytes $inner[0]) + '>=' + (Get-BerText $Bytes $inner[1]) + ')' }
            0xA6 { return '(' + (Get-BerText $Bytes $inner[0]) + '<=' + (Get-BerText $Bytes $inner[1]) + ')' }
            0xA8 { return '(' + (Get-BerText $Bytes $inner[0]) + '~=' + (Get-BerText $Bytes $inner[1]) + ')' }
            0x87 { return '(' + (Get-BerText $Bytes $Element) + '=*)' }
            0xA4 {
                $parts = Get-BerElements -Bytes $Bytes -Start $inner[1].Start -Count $inner[1].Length
                $text = ''
                foreach ($part in $parts) {
                    $value = Get-BerText $Bytes $part
                    if ($part.Tag -eq 0x80) { $text += $value + '*' } elseif ($part.Tag -eq 0x81) { $text += '*' + $value + '*' } else { $text += '*' + $value }
                }
                return '(' + (Get-BerText $Bytes $inner[0]) + '=' + $text.Replace('**', '*') + ')'
            }
            default { return '(?tag=0x' + $Element.Tag.ToString('X2') + ' ' + (Get-BerHex $Bytes $Element.Start $Element.Length) + ')' }
        }
    }

    function ConvertTo-BerElement {
        param([int] $Tag, [byte[]] $Contents)
        $element = New-Object System.IO.MemoryStream
        $element.WriteByte($Tag)
        if ($Contents.Length -lt 0x80) {
            $element.WriteByte($Contents.Length)
        } else {
            $lengthOctets = New-Object System.Collections.Generic.List[byte]
            $remaining = $Contents.Length
            while ($remaining -gt 0) { $lengthOctets.Insert(0, [byte] ($remaining -band 0xFF)); $remaining = [math]::Floor($remaining / 256) }
            $element.WriteByte(0x80 + $lengthOctets.Count)
            $element.Write($lengthOctets.ToArray(), 0, $lengthOctets.Count)
        }
        $element.Write($Contents, 0, $Contents.Length)
        return , $element.ToArray()
    }

    function ConvertTo-BerInteger {
        param([int] $Tag, [long] $Value)
        $octets = New-Object System.Collections.Generic.List[byte]
        do {
            $octets.Insert(0, [byte] ($Value -band 0xFF))
            $Value = $Value -shr 8
        } while (-not (($Value -eq 0 -and $octets[0] -lt 0x80) -or ($Value -eq -1 -and $octets[0] -ge 0x80)))
        return , (ConvertTo-BerElement -Tag $Tag -Contents $octets.ToArray())
    }

    function Join-Bytes {
        param([object[]] $Parts)
        $joined = New-Object System.IO.MemoryStream
        foreach ($part in $Parts) { $joined.Write([byte[]] $part, 0, $part.Length) }
        return , $joined.ToArray()
    }

    function ConvertFrom-HexText {
        param([string] $Hex)
        $bytes = New-Object byte[] ($Hex.Length / 2)
        for ($index = 0; $index -lt $bytes.Length; $index++) { $bytes[$index] = [System.Convert]::ToByte($Hex.Substring($index * 2, 2), 16) }
        return , $bytes
    }

    # The next override for Operation (BIND, SEARCH, ROOTDSE, EXTENDED, ...), as Code,
    # Diagnostic, SASL credentials and matched DN, or $null for none.
    function Get-LdapOverride {
        param([string] $Operation)
        if (-not $Overrides.ContainsKey($Operation)) { return $null }
        $list = $Overrides[$Operation]
        $count = if ($replyCounts.ContainsKey($Operation)) { $replyCounts[$Operation] } else { 0 }
        $replyCounts[$Operation] = $count + 1
        $text = $list[[math]::Min($count, $list.Count - 1)]
        if ($text -eq 'CLOSE' -or $text -eq 'SILENT') { return [pscustomobject] @{ Action = $text } }
        $fields = $text.Split([char] '|')
        $credentials = if ($fields.Count -gt 2 -and $fields[2] -ne '') { ConvertFrom-HexText -Hex $fields[2] } else { $null }
        $matchedDn = if ($fields.Count -gt 3 -and $fields[3] -ne '') { ConvertFrom-HexText -Hex $fields[3] } else { New-Object byte[] 0 }
        $diagnostic = if ($fields.Count -gt 1) { $fields[1] } else { '' }
        return [pscustomobject] @{ Action = 'REPLY'; Code = [int] $fields[0]; Diagnostic = $diagnostic; Credentials = $credentials; MatchedDn = $matchedDn }
    }

    # An LDAPResult (RFC 4511 section 4.1.9) under Tag, with Extra appended to its sequence.
    function ConvertTo-LdapResponse {
        param([long] $MessageId, [int] $Tag, [int] $Code, [string] $Diagnostic, [byte[]] $Extra, [byte[]] $MatchedDn)
        # An empty array assigned from an if expression arrives as $null.
        if ($null -eq $MatchedDn) { $MatchedDn = New-Object byte[] 0 }
        $result = Join-Bytes @(
            (ConvertTo-BerInteger -Tag 0x0A -Value $Code),
            (ConvertTo-BerElement -Tag 0x04 -Contents $MatchedDn),
            (ConvertTo-BerElement -Tag 0x04 -Contents $utf8.GetBytes($Diagnostic)),
            $Extra)
        return , (ConvertTo-BerElement -Tag 0x30 -Contents (Join-Bytes @((ConvertTo-BerInteger -Tag 0x02 -Value $MessageId), (ConvertTo-BerElement -Tag $Tag -Contents $result))))
    }

    # A SearchResultEntry for one -LdapEntry: 'dn: ...' then 'type: value' lines.
    function ConvertTo-LdapEntry {
        param([long] $MessageId, [string] $Text)
        $dn = ''
        $attributes = New-Object System.Collections.Specialized.OrderedDictionary
        foreach ($line in ($Text -split "`n")) {
            $line = $line.TrimEnd("`r")
            $separator = $line.IndexOf(':')
            if ($separator -lt 1) { continue }
            $type = $line.Substring(0, $separator)
            if ($line.Length -gt $separator + 1 -and $line[$separator + 1] -eq ':') {
                $value = [System.Convert]::FromBase64String($line.Substring($separator + 2).Trim())
            } else {
                $value = $utf8.GetBytes($line.Substring($separator + 1).TrimStart(' '))
            }
            if ($type -ieq 'dn') { $dn = $utf8.GetString($value); continue }
            if (-not $attributes.Contains($type)) { $attributes[$type] = New-Object System.Collections.Generic.List[byte[]] }
            $attributes[$type].Add($value)
        }
        $partials = New-Object System.Collections.Generic.List[object]
        foreach ($type in $attributes.Keys) {
            $values = Join-Bytes @($attributes[$type] | ForEach-Object { , (ConvertTo-BerElement -Tag 0x04 -Contents $_) })
            $partials.Add((ConvertTo-BerElement -Tag 0x30 -Contents (Join-Bytes @((ConvertTo-BerElement -Tag 0x04 -Contents $utf8.GetBytes($type)), (ConvertTo-BerElement -Tag 0x31 -Contents $values)))))
        }
        $entry = Join-Bytes @((ConvertTo-BerElement -Tag 0x04 -Contents $utf8.GetBytes($dn)), (ConvertTo-BerElement -Tag 0x30 -Contents (Join-Bytes $partials.ToArray())))
        return , (ConvertTo-BerElement -Tag 0x30 -Contents (Join-Bytes @((ConvertTo-BerInteger -Tag 0x02 -Value $MessageId), (ConvertTo-BerElement -Tag 0x64 -Contents $entry))))
    }

    # The transcript line for one request, and the operation name its override uses.
    function Get-LdapRequestSummary {
        param([byte[]] $Bytes, $Operation)
        $fields = Get-BerElements -Bytes $Bytes -Start $Operation.Start -Count $Operation.Length
        switch ($Operation.Tag) {
            0x60 {
                $authentication = $fields[2]
                $how = switch ($authentication.Tag) {
                    0x80 { 'simple "' + (Get-BerText $Bytes $authentication) + '"' }
                    0xA3 {
                        $sasl = Get-BerElements -Bytes $Bytes -Start $authentication.Start -Count $authentication.Length
                        $credentials = if ($sasl.Count -gt 1) { ' credentials ' + (Get-BerHex $Bytes $sasl[1].Start $sasl[1].Length) } else { ' no credentials' }
                        'sasl ' + (Get-BerText $Bytes $sasl[0]) + $credentials
                    }
                    default { 'choice 0x' + $authentication.Tag.ToString('X2') + ' ' + (Get-BerHex $Bytes $authentication.Start $authentication.Length) }
                }
                return @('BIND', ('bindRequest version ' + (Get-BerInteger $Bytes $fields[0]) + ' name "' + (Get-BerText $Bytes $fields[1]) + '" ' + $how))
            }
            0x42 { return @('UNBIND', 'unbindRequest') }
            0x63 {
                $attributeElements = Get-BerElements -Bytes $Bytes -Start $fields[7].Start -Count $fields[7].Length
                $attributes = @($attributeElements | ForEach-Object { Get-BerText $Bytes $_ })
                $searchName = if ($fields[0].Length -eq 0) { 'ROOTDSE' } else { 'SEARCH' }
                return @($searchName, ('searchRequest base "' + (Get-BerText $Bytes $fields[0]) + '" scope ' + (Get-BerInteger $Bytes $fields[1]) + ' deref ' + (Get-BerInteger $Bytes $fields[2]) + ' sizeLimit ' + (Get-BerInteger $Bytes $fields[3]) + ' timeLimit ' + (Get-BerInteger $Bytes $fields[4]) + ' typesOnly ' + (Get-BerHex $Bytes $fields[5].Start $fields[5].Length) + ' filter ' + (ConvertTo-FilterText -Bytes $Bytes -Element $fields[6]) + ' attributes [' + ($attributes -join ', ') + ']'))
            }
            0x77 {
                $name = if ($fields.Count -gt 0) { Get-BerText $Bytes $fields[0] } else { '' }
                return @('EXTENDED', ('extendedRequest ' + $name))
            }
            0x50 { return @('ABANDON', ('abandonRequest ' + (Get-BerInteger $Bytes $Operation))) }
            default { return @(('OP' + $Operation.Tag.ToString('X2')), ('operation 0x' + $Operation.Tag.ToString('X2'))) }
        }
    }

    # The replies to one request: none for unbind and abandon, entries then a done for a
    # search, and an LDAPResult of the operation's response type for everything else.
    function Get-LdapReplies {
        param([long] $MessageId, [string] $Name, [int] $OperationTag, [string] $Summary)
        $replies = New-Object System.Collections.Generic.List[object]
        if ($Name -eq 'UNBIND' -or $Name -eq 'ABANDON') { return , $replies }
        $override = Get-LdapOverride -Operation $Name
        if ($null -ne $override -and $override.Action -ne 'REPLY') { return $override.Action }
        $defaultCode = if ($Name -eq 'EXTENDED' -or $Name.StartsWith('OP')) { 2 } else { 0 }
        $code = if ($null -ne $override) { $override.Code } else { $defaultCode }
        $diagnostic = if ($null -ne $override) { $override.Diagnostic } else { '' }
        $extra = New-Object byte[] 0
        $matched = if ($null -ne $override) { $override.MatchedDn } else { New-Object byte[] 0 }
        # serverSaslCreds is [7] in a BindResponse; responseValue is [11] in an ExtendedResponse.
        $extraTag = if ($Name -eq 'BIND') { 0x87 } else { 0x8B }
        if ($null -ne $override -and $null -ne $override.Credentials) { $extra = ConvertTo-BerElement -Tag $extraTag -Contents $override.Credentials }
        if ($Name -eq 'SEARCH' -or $Name -eq 'ROOTDSE') {
            # An entry written with an empty dn is the root DSE: it answers searches of the
            # empty base, and every other entry answers every other search.
            foreach ($entry in $Entries) {
                $isRootDse = $entry -match '(?im)^dn:[ \t]*\r?$'
                if ($isRootDse -eq ($Name -eq 'ROOTDSE')) { $replies.Add((ConvertTo-LdapEntry -MessageId $MessageId -Text $entry)) }
            }
            $replies.Add((ConvertTo-LdapResponse -MessageId $MessageId -Tag 0x65 -Code $code -Diagnostic $diagnostic -Extra $extra -MatchedDn $matched))
        } elseif ($Name -eq 'BIND') {
            $replies.Add((ConvertTo-LdapResponse -MessageId $MessageId -Tag 0x61 -Code $code -Diagnostic $diagnostic -Extra $extra -MatchedDn $matched))
        } elseif ($Name -eq 'EXTENDED') {
            # A StartTLS success names the operation in responseName [10] (RFC 4511 section 4.14.2).
            if ($code -eq 0 -and $Summary -eq 'extendedRequest 1.3.6.1.4.1.1466.20037') {
                $extra = Join-Bytes @((ConvertTo-BerElement -Tag 0x8A -Contents $utf8.GetBytes('1.3.6.1.4.1.1466.20037')), $extra)
            }
            $replies.Add((ConvertTo-LdapResponse -MessageId $MessageId -Tag 0x78 -Code $code -Diagnostic $diagnostic -Extra $extra -MatchedDn $matched))
        } else {
            # An operation with a response type of tag + 1 (compare, add, delete, modify,
            # modify DN); anything else is answered as an extended response.
            $responseTag = if (@(0x66, 0x68, 0x4A, 0x6C, 0x6E) -contains $OperationTag) { $OperationTag + 1 } else { 0x78 }
            if ($OperationTag -eq 0x4A) { $responseTag = 0x6B }
            $replies.Add((ConvertTo-LdapResponse -MessageId $MessageId -Tag $responseTag -Code $code -Diagnostic $diagnostic -Extra $extra -MatchedDn $matched))
        }
        return , $replies
    }

    $connectionNumber = 0
    while ($true) {
        try {
            $client = $Listener.AcceptTcpClient()
        } catch {
            break  # The listener was stopped: curl has exited.
        }
        $connectionNumber++
        [void] $Transcript.Append("= connection $connectionNumber accepted`r`n")
        try {
            $stream = $client.GetStream()
            $stream.ReadTimeout = $IdleMilliseconds
            if ($ImplicitTls) {
                $secure = New-Object System.Net.Security.SslStream($stream, $false)
                try {
                    $secure.AuthenticateAsServer($TlsCertificate, $false, [System.Security.Authentication.SslProtocols]::Tls12, $false)
                } catch {
                    [void] $Transcript.Append("= TLS handshake failed`r`n")
                    continue
                }
                $secure.ReadTimeout = $IdleMilliseconds
                $stream = $secure
                [void] $Transcript.Append("= TLS handshake completed`r`n")
            }
            while ($true) {
                $message = Read-LdapMessage -Stream $stream
                if ($null -eq $message) { [void] $Transcript.Append("= curl closed the connection or went idle`r`n"); break }
                $received.Write($message, 0, $message.Length)
                $isWrapped = $message[0] -ne 0x30
                if ($isWrapped) {
                    [void] $Transcript.Append("> SASL-wrapped buffer of $($message.Length - 4) bytes: " + (Get-BerHex $message 0 $message.Length) + "`r`n")
                    if ($null -eq $KerberosAcceptor) {
                        [void] $Transcript.Append("= server closed the connection: the recorder has no SASL security layer`r`n")
                        break
                    }
                    $answer = Invoke-KerberosAcceptor -Request ('unwrap ' + (Get-BerHex $message 4 ($message.Length - 4)))
                    if ($answer[0] -ne 'ok') {
                        [void] $Transcript.Append("= server closed the connection: the Kerberos acceptor could not unwrap it`r`n")
                        break
                    }
                    [void] $Transcript.Append("=   unwrapped ($($answer[2])) to $($answer[1])`r`n")
                    $message = ConvertFrom-HexText -Hex $answer[1]
                }
                $outer =(Get-BerElements -Bytes $message -Start 0 -Count $message.Length)[0]
                $parts = Get-BerElements -Bytes $message -Start $outer.Start -Count $outer.Length
                $messageId = Get-BerInteger $message $parts[0]
                $summary = Get-LdapRequestSummary -Bytes $message -Operation $parts[1]
                $controls = if ($parts.Count -gt 2) { ' controls ' + (Get-BerHex $message $parts[2].Start $parts[2].Length) } else { '' }
                [void] $Transcript.Append("> #$messageId $($summary[1])$controls`r`n")
                [void] $Transcript.Append(">   " + (Get-BerHex $message 0 $message.Length) + "`r`n")
                if ($summary[0] -eq 'UNBIND') { break }
                $kerberosReply = if ($null -ne $KerberosAcceptor -and $summary[0] -eq 'BIND') { Get-KerberosBindReply -MessageId $messageId -Summary $summary[1] } else { $null }
                if ($null -ne $kerberosReply) {
                    $replies = New-Object System.Collections.Generic.List[object]
                    $replies.Add($kerberosReply)
                } else {
                    $replies = Get-LdapReplies -MessageId $messageId -Name $summary[0] -OperationTag $parts[1].Tag -Summary $summary[1]
                }
                if ($replies -is [string]) {
                    if ($replies -eq 'CLOSE') { [void] $Transcript.Append("= server closed the connection`r`n"); break }
                    [void] $Transcript.Append("= server sent no reply`r`n")
                    continue
                }
                foreach ($reply in $replies) {
                    if ($isWrapped) {
                        # A reply to a wrapped request goes back wrapped, behind its length.
                        $token = ConvertFrom-HexText -Hex (Invoke-KerberosAcceptor -Request ('wrap ' + (Get-BerHex $reply 0 $reply.Length)))[1]
                        $length = [byte[]] @((($token.Length -shr 24) -band 0xFF), (($token.Length -shr 16) -band 0xFF), (($token.Length -shr 8) -band 0xFF), ($token.Length -band 0xFF))
                        $stream.Write($length, 0, 4)
                        $stream.Write($token, 0, $token.Length)
                    } else {
                        $stream.Write($reply, 0, $reply.Length)
                    }
                    $replyOuter = (Get-BerElements -Bytes $reply -Start 0 -Count $reply.Length)[0]
                    $replyParts = Get-BerElements -Bytes $reply -Start $replyOuter.Start -Count $replyOuter.Length
                    $replyName = switch ($replyParts[1].Tag) { 0x61 { 'bindResponse' } 0x64 { 'searchResultEntry' } 0x65 { 'searchResultDone' } 0x78 { 'extendedResponse' } default { 'response 0x' + $replyParts[1].Tag.ToString('X2') } }
                    if ($replyParts[1].Tag -ne 0x64) {
                        $codeElement = (Get-BerElements -Bytes $reply -Start $replyParts[1].Start -Count $replyParts[1].Length)[0]
                        $replyName += ' ' + (Get-BerInteger $reply $codeElement)
                    }
                    [void] $Transcript.Append("< #$messageId $replyName`r`n")
                }
                $stream.Flush()
                # A StartTLS request answered success (RFC 4511 section 4.14): TLS begins with
                # the next byte, in both directions.
                $isStartTls = $summary[1] -eq 'extendedRequest 1.3.6.1.4.1.1466.20037'
                if ($isStartTls -and $stream -isnot [System.Net.Security.SslStream] -and $replies.Count -eq 1 -and $replyName -eq 'extendedResponse 0') {
                    $secure = New-Object System.Net.Security.SslStream($stream, $false)
                    try {
                        $secure.AuthenticateAsServer($TlsCertificate, $false, [System.Security.Authentication.SslProtocols]::Tls12, $false)
                    } catch {
                        [void] $Transcript.Append("= TLS handshake failed`r`n")
                        break
                    }
                    $secure.ReadTimeout = $IdleMilliseconds
                    $stream = $secure
                    [void] $Transcript.Append("= TLS handshake completed`r`n")
                }
            }
        } catch [System.IO.IOException] {
            [void] $Transcript.Append("= connection broken`r`n")
        } catch {
            # A message the recorder cannot decode ends the connection, not the recording.
            [void] $Transcript.Append("= recorder could not answer: $($_.Exception.Message) $($_.InvocationInfo.ScriptLineNumber)`r`n")
        } finally {
            $client.Close()
        }
    }
    return , @(, $received.ToArray())
}

# The -QuicInitial and -DnsQuery recorder: every datagram curl sends to the listening UDP socket, each
# written to $Datagrams behind its length as two big-endian bytes, until the main script
# closes the socket once curl has exited. Nothing is ever sent back.
$recordUdpDatagrams = {
    param($Listener, [System.IO.MemoryStream] $Datagrams, [System.Net.IPAddress] $ListenAddress)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $buffer = New-Object byte[] 65536
    $anyAddress = if ($ListenAddress.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetworkV6) { [System.Net.IPAddress]::IPv6Any } else { [System.Net.IPAddress]::Any }
    while ($true) {
        [System.Net.EndPoint] $from = New-Object System.Net.IPEndPoint($anyAddress, 0)
        try {
            $count = $Listener.ReceiveFrom($buffer, [ref] $from)
        } catch [System.ObjectDisposedException] {
            break
        } catch [System.Net.Sockets.SocketException] {
            # Closing the socket ends a blocked receive this way; anything else is an ICMP
            # report from an earlier datagram, which says nothing about curl's next one.
            if ($_.Exception.SocketErrorCode -eq [System.Net.Sockets.SocketError]::Interrupted -or $_.Exception.SocketErrorCode -eq [System.Net.Sockets.SocketError]::OperationAborted) { break }
            continue
        }
        $Datagrams.WriteByte([byte] ($count -shr 8))
        $Datagrams.WriteByte([byte] ($count -band 0xFF))
        $Datagrams.Write($buffer, 0, $count)
    }
}

# The -Tftp server: one transfer over UDP. The first datagram arrives on the listening
# socket; every reply goes out from a new socket, the server's transfer identifier. It
# returns every datagram curl sent, as one array, writes the transcript into $Transcript
# and the DATA curl wrote into $UploadedData.
$serveTftpSession = {
    param($Listener, [byte[]] $DataBytes, [byte[]] $FirstReply, [System.Text.StringBuilder] $Transcript, [System.IO.MemoryStream] $UploadedData, [int] $IdleMilliseconds, [System.Net.IPAddress] $ListenAddress)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $received = New-Object System.IO.MemoryStream
    $buffer = New-Object byte[] 65536
    $anyAddress = if ($ListenAddress.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetworkV6) { [System.Net.IPAddress]::IPv6Any } else { [System.Net.IPAddress]::Any }
    # The main script closes the listening socket once curl has exited.
    $state = @{ ListenerOpen = $true }

    # One transcript line: direction, both ports, and the bytes with every byte outside
    # printable ASCII written \xHH and a backslash as \\.
    function Add-TranscriptDatagram {
        param([bool] $FromCurl, [int] $ServerPort, [int] $CurlPort, [byte[]] $Bytes)
        $line = New-Object System.Text.StringBuilder
        [void] $line.Append($(if ($FromCurl) { "> curl:$CurlPort -> server:$ServerPort " } else { "< server:$ServerPort -> curl:$CurlPort " }))
        foreach ($byte in $Bytes) {
            if ($byte -eq 92) { [void] $line.Append('\\') }
            elseif ($byte -ge 32 -and $byte -le 126) { [void] $line.Append([char] $byte) }
            else { [void] $line.Append('\x' + $byte.ToString('X2')) }
        }
        [void] $Transcript.Append("$line`r`n")
    }

    # One datagram from Socket, recorded as curl's, with the endpoint it came from.
    function Receive-FromSocket {
        param($Socket)
        [System.Net.EndPoint] $from = New-Object System.Net.IPEndPoint($anyAddress, 0)
        $count = $Socket.ReceiveFrom($buffer, [ref] $from)
        [byte[]] $bytes = New-Object byte[] $count
        [Array]::Copy($buffer, $bytes, $count)
        $received.Write($bytes, 0, $count)
        Add-TranscriptDatagram -FromCurl $true -ServerPort ([System.Net.IPEndPoint] $Socket.LocalEndPoint).Port -CurlPort ([System.Net.IPEndPoint] $from).Port -Bytes $bytes
        return @{ Bytes = $bytes; From = $from }
    }

    function Send-Datagram {
        param([byte[]] $Bytes)
        [void] $transfer.SendTo($Bytes, $curlEndPoint)
        Add-TranscriptDatagram -FromCurl $false -ServerPort ([System.Net.IPEndPoint] $transfer.LocalEndPoint).Port -CurlPort ([System.Net.IPEndPoint] $curlEndPoint).Port -Bytes $Bytes
    }

    # The next datagram curl sends to the transfer socket, or $null after IdleMilliseconds
    # of silence. Datagrams it sends to the listening port meanwhile are recorded only.
    function Receive-Datagram {
        $deadline = [DateTime]::UtcNow.AddMilliseconds($IdleMilliseconds)
        while ($true) {
            $remaining = ($deadline - [DateTime]::UtcNow).TotalMilliseconds
            if ($remaining -le 0) { return $null }
            $ready = New-Object System.Collections.ArrayList
            [void] $ready.Add($transfer)
            if ($state.ListenerOpen) { [void] $ready.Add($Listener) }
            try {
                [System.Net.Sockets.Socket]::Select($ready, $null, $null, [int] ($remaining * 1000))
            } catch [System.ObjectDisposedException] {
                $state.ListenerOpen = $false
                continue
            }
            if ($ready.Count -eq 0) { return $null }
            try {
                $datagram = Receive-FromSocket -Socket $ready[0]
            } catch [System.Net.Sockets.SocketException] {
                continue  # An ICMP port unreachable from an earlier send, reported here.
            } catch [System.ObjectDisposedException] {
                $state.ListenerOpen = $false
                continue
            }
            if ($ready[0] -eq $transfer) { return , $datagram.Bytes }
        }
    }

    function Get-Opcode {
        param([byte[]] $Packet)
        if ($Packet.Length -lt 2) { return -1 }
        return $Packet[0] * 256 + $Packet[1]
    }

    # Sends Packet and waits for curl's packet with Opcode and Block, sending Packet again
    # after each silence, three times at most. $null when curl sends ERROR or stays silent.
    function Send-AndAwait {
        param([byte[]] $Packet, [int] $Opcode, [int] $Block)
        for ($attempt = 0; $attempt -le 3; $attempt++) {
            Send-Datagram -Bytes $Packet
            while ($true) {
                $answer = Receive-Datagram
                if ($null -eq $answer) { break }
                $answerOpcode = Get-Opcode -Packet $answer
                if ($answerOpcode -eq 5) { return $null }
                if ($answerOpcode -eq $Opcode -and $answer.Length -ge 4 -and ($answer[2] * 256 + $answer[3]) -eq $Block) { return , $answer }
            }
        }
        return $null
    }

    # The name-value pairs of a request's or an OACK's options, from its field FirstOption on.
    function Get-OptionPairs {
        param([byte[]] $Packet, [int] $FirstOption)
        $fields = $latin1.GetString($Packet, 2, $Packet.Length - 2).Split([char] 0)
        $pairs = New-Object System.Collections.Generic.List[object]
        for ($index = $FirstOption; $index + 1 -lt $fields.Length; $index += 2) {
            if ($fields[$index].Length -gt 0) { $pairs.Add(@($fields[$index], $fields[$index + 1])) }
        }
        return , $pairs
    }

    function Get-BlockSize {
        param($Pairs)
        foreach ($pair in $Pairs) {
            $size = 0
            if ($pair[0] -ieq 'blksize' -and [int]::TryParse($pair[1], [ref] $size)) { return $size }
        }
        return 512
    }

    # The OACK accepting the options the server knows, or $null when it knows none.
    function New-OptionAcknowledgement {
        param($Pairs, [bool] $IsRead)
        $accepted = New-Object System.Text.StringBuilder
        foreach ($pair in $Pairs) {
            $value = 0
            $known = [int]::TryParse($pair[1], [ref] $value)
            $answer = switch ($pair[0].ToLowerInvariant()) {
                'blksize' { if ($known -and $value -ge 8) { [Math]::Min($value, 65464) } }
                'tsize' { if ($IsRead) { $DataBytes.Length } elseif ($known) { $value } }
                'timeout' { if ($known) { $value } }
            }
            if ($null -ne $answer) { [void] $accepted.Append("$($pair[0])`0$answer`0") }
        }
        if ($accepted.Length -eq 0) { return $null }
        return , ([byte[]] (@(0, 6) + $latin1.GetBytes($accepted.ToString())))
    }

    function New-BlockPacket {
        param([int] $Opcode, [int] $Block)
        return , ([byte[]] @(0, $Opcode, [Math]::Floor(($Block % 65536) / 256), ($Block % 256)))
    }

    $request = $null
    while ($null -eq $request) {
        try {
            if (-not $Listener.Poll(1000000, [System.Net.Sockets.SelectMode]::SelectRead)) { continue }
            $request = Receive-FromSocket -Socket $Listener
        } catch [System.ObjectDisposedException] {
            return , @(, $received.ToArray())  # The listener was closed: curl never sent a request.
        } catch [System.Net.Sockets.SocketException] {
            continue
        }
    }
    $curlEndPoint = $request.From
    [byte[]] $requestBytes = $request.Bytes
    $transfer = New-Object System.Net.Sockets.Socket($ListenAddress.AddressFamily, [System.Net.Sockets.SocketType]::Dgram, [System.Net.Sockets.ProtocolType]::Udp)
    try {
        $transfer.Bind((New-Object System.Net.IPEndPoint($ListenAddress, 0)))
        $requestOpcode = Get-Opcode -Packet $requestBytes
        if ($requestOpcode -ne 1 -and $requestOpcode -ne 2) {
            Send-Datagram -Bytes ([byte[]] (@(0, 5, 0, 4) + $latin1.GetBytes("Illegal TFTP operation`0")))
            return , @(, $received.ToArray())
        }
        $isRead = $requestOpcode -eq 1
        $blockSize = 512
        $opening = $null
        if ($FirstReply.Length -gt 0) {
            $opening = $FirstReply
            if ((Get-Opcode -Packet $FirstReply) -ne 6) {
                # Not an OACK: the transfer ends here; record what curl answers.
                Send-Datagram -Bytes $FirstReply
                while ($null -ne (Receive-Datagram)) { }
                return , @(, $received.ToArray())
            }
            $blockSize = Get-BlockSize -Pairs (Get-OptionPairs -Packet $FirstReply -FirstOption 0)
        } else {
            $opening = New-OptionAcknowledgement -Pairs (Get-OptionPairs -Packet $requestBytes -FirstOption 2) -IsRead $isRead
            if ($null -ne $opening) { $blockSize = Get-BlockSize -Pairs (Get-OptionPairs -Packet $opening -FirstOption 0) }
        }

        if ($isRead) {
            # After an OACK curl acknowledges block 0 before DATA 1 is sent.
            if ($null -ne $opening -and $null -eq (Send-AndAwait -Packet $opening -Opcode 4 -Block 0)) { return , @(, $received.ToArray()) }
            $block = 1
            $offset = 0
            while ($true) {
                $length = [Math]::Min($blockSize, $DataBytes.Length - $offset)
                $packet = New-Object byte[] (4 + $length)
                [Array]::Copy((New-BlockPacket -Opcode 3 -Block $block), $packet, 4)
                [Array]::Copy($DataBytes, $offset, $packet, 4, $length)
                if ($null -eq (Send-AndAwait -Packet $packet -Opcode 4 -Block ($block % 65536))) { break }
                $offset += $length
                if ($length -lt $blockSize) { break }  # The short block was the last.
                $block++
            }
        } else {
            # A write is opened by the OACK, or by ACK 0 when there is none.
            $packet = if ($null -ne $opening) { $opening } else { New-BlockPacket -Opcode 4 -Block 0 }
            $block = 1
            while ($true) {
                $data = Send-AndAwait -Packet $packet -Opcode 3 -Block ($block % 65536)
                if ($null -eq $data) { break }
                $UploadedData.Write($data, 4, $data.Length - 4)
                $packet = New-BlockPacket -Opcode 4 -Block $block
                if ($data.Length - 4 -lt $blockSize) {
                    Send-Datagram -Bytes $packet  # The short block was the last.
                    break
                }
                $block++
            }
        }
    } finally {
        $transfer.Close()
    }
    return , @(, $received.ToArray())
}

function New-IssuedByThrowawayRoot {
    # Signs Request with a throwaway root CA named by no store and writes the root's PEM
    # to RootCertificateFile. Neither certificate names a CRL or OCSP endpoint.
    param($Request, $Key, [string] $RootCertificateFile, [System.DateTimeOffset] $NotBefore, [System.DateTimeOffset] $NotAfter)
    $rootKey = New-Object System.Security.Cryptography.RSACng(2048)
    try {
        $rootRequest = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest('CN=Record-CurlExchange throwaway root', $rootKey, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $rootRequest.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($true, $false, 0, $true)))
        $rootRequest.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509KeyUsageExtension([System.Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyCertSign, $true)))
        $root = $rootRequest.CreateSelfSigned($NotBefore.AddMinutes(-5), $NotAfter.AddDays(1))
        try {
            $pem = "-----BEGIN CERTIFICATE-----`n" + [System.Convert]::ToBase64String($root.RawData, [System.Base64FormattingOptions]::InsertLineBreaks) + "`n-----END CERTIFICATE-----`n"
            [System.IO.File]::WriteAllText($RootCertificateFile, $pem.Replace("`r`n", "`n"))
            $serial = New-Object byte[] 16
            [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($serial)
            $serial[0] = $serial[0] -band 0x7F
            $issued = $Request.Create($root, $NotBefore, $NotAfter, $serial)
            try {
                return [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::CopyWithPrivateKey($issued, $Key)
            } finally {
                $issued.Reset()
            }
        } finally {
            $root.Reset()
        }
    } finally {
        $rootKey.Dispose()
    }
}

function New-ThrowawayTlsCertificate {
    # Schannel will not serve the ephemeral key CreateSelfSigned returns, so the
    # certificate is reloaded from its PFX export. Loaded without PersistKeySet, its key
    # container is deleted when the certificate is reset; no store is touched. With a
    # RootCertificateFile the leaf is issued by a throwaway root whose PEM is written there.
    # -Exportable lets the key be exported again, for the -TlsRenegotiationOff relay.
    # RSACng is Windows only; elsewhere (the OpenLDAP build runs on Linux, ADR-0076) the
    # platform's own RSA does the same job.
    param([string] $RootCertificateFile, [switch] $Exportable)
    $rsa = if ([System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT) { New-Object System.Security.Cryptography.RSACng(2048) } else { [System.Security.Cryptography.RSA]::Create(2048) }
    try {
        $request = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest('CN=127.0.0.1', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $alternativeNames = New-Object System.Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder
        $alternativeNames.AddIpAddress([System.Net.IPAddress]::Loopback)
        $request.CertificateExtensions.Add($alternativeNames.Build())
        $now = [System.DateTimeOffset]::UtcNow
        $selfSigned = if ([string]::IsNullOrEmpty($RootCertificateFile)) {
            $request.CreateSelfSigned($now.AddMinutes(-5), $now.AddDays(1))
        } else {
            New-IssuedByThrowawayRoot -Request $request -Key $rsa -RootCertificateFile $RootCertificateFile -NotBefore $now.AddMinutes(-5) -NotAfter $now.AddDays(1)
        }
        try {
            $pfx = $selfSigned.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx)
        } finally {
            $selfSigned.Reset()
        }
    } finally {
        $rsa.Dispose()
    }
    if ($Exportable) {
        return New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($pfx, [string] $null, [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable)
    }
    return New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(, $pfx)
}

# The -TlsRenegotiationOff and -TlsAlpn relay: a .NET 10 file-based app, because only .NET 5
# and later can refuse renegotiation or offer ALPN (.NET Framework's SslStream has neither).
# Arguments: listen address, port, PFX path, PFX password, SslProtocols as an integer,
# "true" or "false" for renegotiation allowed, the ALPN protocol IDs comma-separated ("-"
# for none), and the path of alpn.txt ("-" for none). It reads the backend port from its
# first line of standard input, prints "listening" once bound, then relays each connection
# whose handshake succeeds to 127.0.0.1:<backend port> until it is killed. With an alpn.txt
# path it appends one line per completed handshake: the agreed protocol ID, or "none".
$tlsRelaySource = @'
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

var listenAddress = IPAddress.Parse(args[0]);
var port = int.Parse(args[1]);
using var certificate = X509CertificateLoader.LoadPkcs12FromFile(args[2], args[3]);
var protocols = (SslProtocols)int.Parse(args[4]);
var allowRenegotiation = bool.Parse(args[5]);
List<SslApplicationProtocol>? applicationProtocols = args[6] == "-"
    ? null
    : args[6].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => new SslApplicationProtocol(id)).ToList();
var agreedProtocolPath = args[7] == "-" ? null : args[7];
var agreedProtocolLock = new object();
// Windows PowerShell's standard input writer may lead with a byte order mark; keep the digits.
var backendPort = int.Parse(string.Concat(Console.ReadLine()!.Where(char.IsAsciiDigit)));
var listener = new TcpListener(listenAddress, port);
listener.Start();
Console.WriteLine("listening");

while (true)
{
    _ = RelayAsync(await listener.AcceptTcpClientAsync());
}

async Task RelayAsync(TcpClient client)
{
    using (client)
    {
        await using var secured = new SslStream(client.GetStream());
        try
        {
            await secured.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate,
                EnabledSslProtocols = protocols,
                AllowRenegotiation = allowRenegotiation,
                ApplicationProtocols = applicationProtocols,
                ClientCertificateRequired = false,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            });
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException)
        {
            Console.Error.WriteLine($"relay: handshake failed: {exception.Message}");
            return;
        }

        var agreed = secured.NegotiatedApplicationProtocol.Protocol.IsEmpty ? "none" : secured.NegotiatedApplicationProtocol.ToString();
        Console.Error.WriteLine($"relay: handshake completed: {secured.SslProtocol}, {secured.NegotiatedCipherSuite}, ALPN {agreed}");
        if (agreedProtocolPath is not null)
        {
            lock (agreedProtocolLock)
            {
                File.AppendAllText(agreedProtocolPath, agreed + "\n");
            }
        }
        using var backend = new TcpClient();
        await backend.ConnectAsync(IPAddress.Loopback, backendPort);
        var backendStream = backend.GetStream();
        var toBackend = CopyThenShutdownAsync(secured, backendStream, backend.Client);
        try
        {
            await backendStream.CopyToAsync(secured);
            await secured.ShutdownAsync();
        }
        catch (IOException)
        {
            // curl hung up first.
        }
    }
}

static async Task CopyThenShutdownAsync(Stream from, Stream to, Socket toSocket)
{
    try
    {
        await from.CopyToAsync(to);
        toSocket.Shutdown(SocketShutdown.Send);
    }
    catch (Exception exception) when (exception is IOException or ObjectDisposedException or SocketException)
    {
        // The connection closed while bytes were still being relayed.
    }
}
'@

function Start-TlsRelay {
    # Writes the relay and the certificate's PFX under %TEMP%\SurlRecorder and starts the
    # relay. It must start before the backend listener exists: .NET Framework sockets are
    # inheritable, and a relay holding the listening socket would keep a stopped listener's
    # accept waiting. Returns the process and the PFX path, for Connect- and Stop-TlsRelay.
    param($Certificate, [System.Net.IPAddress] $Address, [int] $ListenPort, [int] $Protocols, [bool] $AllowRenegotiation, [string[]] $ApplicationProtocols, [string] $AgreedProtocolPath)
    $directory = Join-Path ([System.IO.Path]::GetTempPath()) 'SurlRecorder'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $source = Join-Path $directory 'TlsRelay.cs'
    [System.IO.File]::WriteAllText($source, $tlsRelaySource, (New-Object System.Text.UTF8Encoding($false)))
    $password = [Guid]::NewGuid().ToString('N')
    $pfxPath = Join-Path $directory "$([Guid]::NewGuid().ToString('N')).pfx"
    [System.IO.File]::WriteAllBytes($pfxPath, $Certificate.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $password))
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = 'dotnet'
    $startInfo.Arguments = (@('run', $source, '--', $Address.ToString(), $ListenPort, $pfxPath, $password, $Protocols, $AllowRenegotiation.ToString().ToLowerInvariant(), $(if ($ApplicationProtocols.Count -gt 0) { $ApplicationProtocols -join ',' } else { '-' }), $(if ($AgreedProtocolPath) { $AgreedProtocolPath } else { '-' })) | ForEach-Object { ConvertTo-CommandLineArgument -Argument ([string] $_) }) -join ' '
    $startInfo.WorkingDirectory = $directory
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.CreateNoWindow = $true
    return @([System.Diagnostics.Process]::Start($startInfo), $pfxPath)
}

function Connect-TlsRelay {
    # Tells the relay the backend port and waits until it listens.
    param($Relay, [int] $BackendPort)
    $Relay[0].StandardInput.WriteLine([string] $BackendPort)
    $Relay[0].StandardInput.Flush()
    $line = $Relay[0].StandardOutput.ReadLine()
    if ($line -ne 'listening') {
        throw "The TLS relay did not start (it printed '$line'); -TlsRenegotiationOff and -TlsAlpn need the .NET 10 SDK's dotnet on PATH."
    }
}

function Stop-TlsRelay {
    # dotnet run starts the relay as its child, so the whole tree is stopped; cmd swallows
    # taskkill's report, which would otherwise be a terminating error here.
    param($Relay)
    & cmd.exe /c "taskkill /T /F /PID $($Relay[0].Id) >nul 2>&1"
    $Relay[0].Dispose()
    if ($Relay[1]) { Remove-Item -LiteralPath $Relay[1] -Force }
}

function Start-TlsSrpRelay {
    # -TlsSrp: starts Run-TlsSrpRelay.cs, which speaks Connect-TlsRelay's protocol. Like
    # Start-TlsRelay, it must start before the backend listener exists. It has no PFX, so
    # the second element is empty and Stop-TlsRelay deletes nothing.
    param([System.Net.IPAddress] $Address, [int] $ListenPort, [string] $User, [string] $Password, [string] $Salt, [string] $RandomBytes, [string] $CaptureDirectory)
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = 'dotnet'
    $startInfo.Arguments = (@('run', '--file', (Join-Path $PSScriptRoot 'FileBasedApps/Run-TlsSrpRelay.cs'), '--', $Address.ToString(), $ListenPort, $User, $Password, $Salt, $RandomBytes, $CaptureDirectory) | ForEach-Object { ConvertTo-CommandLineArgument -Argument ([string] $_) }) -join ' '
    $startInfo.WorkingDirectory = $PSScriptRoot
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.CreateNoWindow = $true
    return @([System.Diagnostics.Process]::Start($startInfo), '')
}

# -KerberosTestKdc: Run-KerberosTestKdc.cs writes the keytab, binds 127.0.0.1:88 and prints
# "listening on ..." on standard output, then serves until its standard input closes.
function Start-KerberosTestKdc {
    param([string] $Password, [string[]] $ServicePrincipals, [string] $Directory)
    $arguments = @('run', '--file', (Join-Path $PSScriptRoot 'FileBasedApps/Run-KerberosTestKdc.cs'), '--', '--password', $Password, '--keytab', (Join-Path $Directory 'service.keytab'), '--log', (Join-Path $Directory 'kdc.log'))
    foreach ($principal in $ServicePrincipals) { $arguments += @('--service', $principal) }
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = 'dotnet'
    $startInfo.Arguments = (@($arguments | ForEach-Object { ConvertTo-CommandLineArgument -Argument $_ }) -join ' ')
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true
    $startInfo.WorkingDirectory = $PSScriptRoot
    $kdcProcess = [System.Diagnostics.Process]::Start($startInfo)
    $kdcError = $kdcProcess.StandardError.ReadToEndAsync()
    # The first run builds the app and its libraries, so the wait is generous.
    $firstLine = $kdcProcess.StandardOutput.ReadLineAsync()
    if (-not $firstLine.Wait(300000) -or $null -eq $firstLine.Result -or -not $firstLine.Result.StartsWith('listening on ')) {
        Stop-KerberosTestKdc -KdcProcess $kdcProcess
        $said = if ($firstLine.IsCompleted) { $firstLine.Result } else { '' }
        throw "The test KDC did not start listening. It said: $said $($kdcError.Result)"
    }
    return $kdcProcess
}

# -KerberosTestKdc outside Windows: an MIT GSS-API curl reads its realm from krb5.conf and its
# ticket from a credential cache, so both are made here, beside the keytab; the result is the
# environment curl runs with.
function Initialize-KerberosClient {
    param([string] $Password, [string] $Directory)
    $configuration = Join-Path $Directory 'krb5.conf'
    $cache = 'FILE:' + (Join-Path $Directory 'tester.ccache')
    $text = "[libdefaults]`n  default_realm = SURL.TEST`n  dns_lookup_kdc = false`n  dns_lookup_realm = false`n  rdns = false`n  dns_canonicalize_hostname = false`n  udp_preference_limit = 1`n[realms]`n  SURL.TEST = {`n    kdc = 127.0.0.1:88`n  }`n[domain_realm]`n  .surl.test = SURL.TEST`n"
    [System.IO.File]::WriteAllText($configuration, $text)
    $environment = @{ KRB5_CONFIG = $configuration; KRB5CCNAME = $cache }
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = 'kinit'
    $startInfo.Arguments = 'tester@SURL.TEST'
    foreach ($name in $environment.Keys) { $startInfo.Environment[$name] = $environment[$name] }
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $kinit = [System.Diagnostics.Process]::Start($startInfo)
    $kinit.StandardInput.WriteLine($Password)
    $kinit.StandardInput.Close()
    $said = $kinit.StandardOutput.ReadToEnd() + $kinit.StandardError.ReadToEnd()
    $kinit.WaitForExit()
    if ($kinit.ExitCode -ne 0) { throw "kinit tester@SURL.TEST exited $($kinit.ExitCode): $said" }
    return $environment
}

function Stop-KerberosTestKdc {
    param([System.Diagnostics.Process] $KdcProcess)
    try { $KdcProcess.StandardInput.Close() } catch [System.IO.IOException] { }
    if (-not $KdcProcess.WaitForExit(10000)) { & cmd.exe /c "taskkill /T /F /PID $($KdcProcess.Id) >nul 2>&1" }
    $KdcProcess.Dispose()
}

# -LdapKerberosAcceptor: Run-KerberosAcceptor.cs reads the keytab the test KDC wrote and prints
# "ready"; then it answers one line per request line until its standard input closes.
function Start-KerberosAcceptor {
    param([string] $Directory)
    $arguments = @('run', '--file', (Join-Path $PSScriptRoot 'FileBasedApps/Run-KerberosAcceptor.cs'), '--', '--keytab', (Join-Path $Directory 'service.keytab'), '--service', 'ldap')
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = 'dotnet'
    $startInfo.Arguments = (@($arguments | ForEach-Object { ConvertTo-CommandLineArgument -Argument $_ }) -join ' ')
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true
    $startInfo.WorkingDirectory = $PSScriptRoot
    $acceptorProcess = [System.Diagnostics.Process]::Start($startInfo)
    $acceptorError = $acceptorProcess.StandardError.ReadToEndAsync()
    # The first run builds the app, so the wait is generous.
    $firstLine = $acceptorProcess.StandardOutput.ReadLineAsync()
    if (-not $firstLine.Wait(300000) -or $firstLine.Result -ne 'ready') {
        Stop-KerberosAcceptor -AcceptorProcess $acceptorProcess
        $said = if ($firstLine.IsCompleted) { $firstLine.Result } else { '' }
        throw "The Kerberos acceptor did not start. It said: $said $($acceptorError.Result)"
    }
    return $acceptorProcess
}

function Stop-KerberosAcceptor {
    param([System.Diagnostics.Process] $AcceptorProcess)
    try { $AcceptorProcess.StandardInput.Close() } catch [System.IO.IOException] { }
    if (-not $AcceptorProcess.WaitForExit(10000)) { & cmd.exe /c "taskkill /T /F /PID $($AcceptorProcess.Id) >nul 2>&1" }
    $AcceptorProcess.Dispose()
}

if ($LibcurlWebSocket -or $LibcurlRtsp) {
    if ([string]::IsNullOrEmpty($Libcurl)) { $Libcurl = Join-Path (Split-Path (Get-ReferenceCurlPath) -Parent) 'libcurl-4.dll' }
    $Libcurl = Assert-PinnedUpstreamCurl -Path $Libcurl -Kind library
} else {
    if ([string]::IsNullOrEmpty($Curl)) { $Curl = Get-ReferenceCurlPath }
    [void] (Assert-PinnedUpstreamCurl -Path $Curl)
}
$responseBytes = New-Object System.Collections.Generic.List[byte[]]
foreach ($text in $Response) { $responseBytes.Add((ConvertFrom-EscapedResponse -Text $text)) }
function ConvertTo-ReplyOverrides {
    # 'VERB=reply' entries as a table of verb to the list of its replies, in order.
    param([string[]] $Entries, [string] $ParameterName)
    $overrides = @{}
    foreach ($entry in $Entries) {
        $separator = $entry.IndexOf('=')
        if ($separator -lt 1) { throw "$ParameterName '$entry' is not VERB=reply." }
        $overrideVerb = $entry.Substring(0, $separator).ToUpperInvariant()
        if (-not $overrides.ContainsKey($overrideVerb)) { $overrides[$overrideVerb] = New-Object System.Collections.Generic.List[string] }
        $overrides[$overrideVerb].Add([System.Text.Encoding]::GetEncoding(28591).GetString((ConvertFrom-EscapedResponse -Text $entry.Substring($separator + 1))))
    }
    return $overrides
}
$ftpOverrides = ConvertTo-ReplyOverrides -Entries $FtpReply -ParameterName 'FtpReply'
$smtpOverrides = ConvertTo-ReplyOverrides -Entries $SmtpReply -ParameterName 'SmtpReply'
$imapOverrides = ConvertTo-ReplyOverrides -Entries $ImapReply -ParameterName 'ImapReply'
$pop3Overrides = ConvertTo-ReplyOverrides -Entries $Pop3Reply -ParameterName 'Pop3Reply'
$ldapOverrides = ConvertTo-ReplyOverrides -Entries $LdapReply -ParameterName 'LdapReply'
# -SaslChallenge rides in each mail mode's table under SASL:<mechanism>, which no verb can be.
$saslChallenges = ConvertTo-ReplyOverrides -Entries $SaslChallenge -ParameterName 'SaslChallenge'
foreach ($mechanismName in $saslChallenges.Keys) {
    foreach ($table in @($smtpOverrides, $imapOverrides, $pop3Overrides)) { $table["SASL:$mechanismName"] = $saslChallenges[$mechanismName] }
}
$transcript = New-Object System.Text.StringBuilder
$uploadedData = New-Object System.IO.MemoryStream
$recordedDatagrams = New-Object System.IO.MemoryStream
$OutDirectory = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine((Get-Location).ProviderPath, $OutDirectory))
New-Item -ItemType Directory -Path $OutDirectory -Force | Out-Null

# Each -ConfigFile is written beside the fixtures, and curl runs there so they name each other by bare name.
$fixtureFileNames = @('request.bin', 'stdout.bin', 'stderr.txt', 'exitcode.txt')
foreach ($entry in $ConfigFile) {
    $separator = $entry.IndexOf('=')
    if ($separator -lt 1) { throw "-ConfigFile $entry is not <name>=<text>." }
    $configFileName = $entry.Substring(0, $separator)
    if ($configFileName.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -ge 0 -or $configFileName -in @('.', '..')) { throw "-ConfigFile name $configFileName is not a bare file name." }
    if ($configFileName -match '^request(-\d+)?\.bin$' -or $fixtureFileNames -contains $configFileName) { throw "-ConfigFile name $configFileName is a fixture file the script writes." }
    [System.IO.File]::WriteAllBytes((Join-Path $OutDirectory $configFileName), [byte[]] (ConvertFrom-EscapedResponse -Text $entry.Substring($separator + 1)))
}

$servedTlsProtocols = switch ($TlsProtocol) {
    'Tls13' { [System.Security.Authentication.SslProtocols]::Tls13 }
    'Tls12AndTls13' { [System.Security.Authentication.SslProtocols]::Tls12 -bor [System.Security.Authentication.SslProtocols]::Tls13 }
    default { [System.Security.Authentication.SslProtocols]::Tls12 }
}
$tlsCertificate = if ($Tls -or $Ftp -or $Smtp -or $Imap -or $Pop3 -or $Ldap) { New-ThrowawayTlsCertificate -RootCertificateFile $TlsRootCertificateFile -Exportable:$useTlsRelay } else { $null }
# With the TLS relay (-TlsRenegotiationOff, -TlsAlpn) the relay does the TLS, so the
# recorder's server serves plaintext.
$servedCertificate = if ($useTlsRelay) { $null } else { $tlsCertificate }
$tlsRelay = $null
# With -TlsAlpn the relay appends each agreed protocol to alpn.txt; it starts empty, so a
# recording in which no handshake completed says so by an empty file.
$agreedProtocolPath = if ($TlsAlpn.Count -gt 0) { Join-Path $OutDirectory 'alpn.txt' } else { $null }
if ($null -ne $agreedProtocolPath) { [System.IO.File]::WriteAllText($agreedProtocolPath, '', [System.Text.Encoding]::ASCII) }
# The test KDC and the Kerberos acceptor start before any socket is opened: a child process
# inherits the recorder's sockets, and an inherited listening socket keeps a server's blocked
# accept from ending when Stop-Listener closes it, so the recording never finished (BL-327).
$kerberosKdc = $null
$kerberosAcceptor = $null
$kerberosClientEnvironment = @{}
# -NoServer binds nothing: the caller's own server answers curl.
$listener = $null
$server = $null
try {
    if ($KerberosTestKdc) { $kerberosKdc = Start-KerberosTestKdc -Password $KerberosPassword -ServicePrincipals $KerberosServicePrincipal -Directory $OutDirectory }
    if ($KerberosTestKdc -and -not $isWindowsHost) { $kerberosClientEnvironment = Initialize-KerberosClient -Password $KerberosPassword -Directory $OutDirectory }
    if ($LdapKerberosAcceptor) { $kerberosAcceptor = Start-KerberosAcceptor -Directory $OutDirectory }
    if ($Tftp -or $QuicInitial -or $DnsQuery) {
        $listener = New-Object System.Net.Sockets.Socket($ListenAddress.AddressFamily, [System.Net.Sockets.SocketType]::Dgram, [System.Net.Sockets.ProtocolType]::Udp)
        $listener.Bind((New-Object System.Net.IPEndPoint($ListenAddress, $Port)))
        $server = [System.Management.Automation.PowerShell]::Create()
    } elseif ($TlsSrp) {
        $tlsRelay = Start-TlsSrpRelay -Address $ListenAddress -ListenPort $Port -User $TlsSrpUser -Password $TlsSrpPassword -Salt $TlsSrpSalt -RandomBytes $TlsSrpRandom -CaptureDirectory $OutDirectory
        $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
        $listener.Start()
        $server = [System.Management.Automation.PowerShell]::Create()
    } elseif ($useTlsRelay) {
        $tlsRelay = Start-TlsRelay -Certificate $tlsCertificate -Address $ListenAddress -ListenPort $Port -Protocols ([int] $servedTlsProtocols) -AllowRenegotiation (-not $TlsRenegotiationOff) -ApplicationProtocols $TlsAlpn -AgreedProtocolPath $agreedProtocolPath
        $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
        $listener.Start()
        $server = [System.Management.Automation.PowerShell]::Create()
    } elseif ($UnixSocket) {
        $listener = New-Object System.Net.Sockets.Socket([System.Net.Sockets.AddressFamily]::Unix, [System.Net.Sockets.SocketType]::Stream, [System.Net.Sockets.ProtocolType]::Unspecified)
        $boundName = if ($UnixSocketAbstract) { "`0" + $UnixSocket } else { $UnixSocket }
        $listener.Bind((New-Object System.Net.Sockets.UnixDomainSocketEndPoint($boundName)))
        $listener.Listen(16)
        $server = [System.Management.Automation.PowerShell]::Create()
    } elseif (-not $NoServer) {
        $listener = New-Object System.Net.Sockets.TcpListener($ListenAddress, $Port)
        $listener.Start()
        $server = [System.Management.Automation.PowerShell]::Create()
    }
} catch {
    if ($null -ne $kerberosAcceptor) { Stop-KerberosAcceptor -AcceptorProcess $kerberosAcceptor }
    if ($null -ne $kerberosKdc) { Stop-KerberosTestKdc -KdcProcess $kerberosKdc }
    throw
}

# -Tftp, -QuicInitial and -DnsQuery listen on a UDP socket, which is closed rather than stopped.
function Stop-Listener {
    if ($listener -is [System.Net.Sockets.Socket]) { $listener.Close() } else { $listener.Stop() }
}
try {
    if ($NoServer) {
        $serverRun = $null
    } elseif ($Ftp) {
        [void] $server.AddScript($serveFtpSession).AddArgument($listener).AddArgument($ftpOverrides).AddArgument([byte[]] (ConvertFrom-EscapedResponse -Text $FtpData)).AddArgument($transcript).AddArgument($uploadedData).AddArgument($tlsCertificate).AddArgument([bool] $Tls).AddArgument($FtpIdleMilliseconds).AddArgument($ListenAddress).AddArgument($sessionHelpers.ToString()).AddArgument($FtpMaxUploadBytes).AddArgument($FtpUploadCapClose).AddArgument($FtpUploadLingerMilliseconds).AddArgument([bool] $FtpProxyProtocol)
    } elseif ($Smtp) {
        [void] $server.AddScript($serveSmtpSession).AddArgument($listener).AddArgument($smtpOverrides).AddArgument($transcript).AddArgument($tlsCertificate).AddArgument([bool] $Tls).AddArgument($SmtpIdleMilliseconds).AddArgument($sessionHelpers.ToString()).AddArgument($SmtpMaxMessageBytes)
    } elseif ($Imap) {
        [void] $server.AddScript($serveImapSession).AddArgument($listener).AddArgument($imapOverrides).AddArgument([byte[]] (ConvertFrom-EscapedResponse -Text $ImapMessage)).AddArgument($transcript).AddArgument($tlsCertificate).AddArgument([bool] $Tls).AddArgument($ImapIdleMilliseconds).AddArgument($sessionHelpers.ToString())
    } elseif ($Pop3) {
        [void] $server.AddScript($servePop3Session).AddArgument($listener).AddArgument($pop3Overrides).AddArgument([byte[]] (ConvertFrom-EscapedResponse -Text $Pop3Message)).AddArgument($transcript).AddArgument($tlsCertificate).AddArgument([bool] $Tls).AddArgument($Pop3IdleMilliseconds).AddArgument($sessionHelpers.ToString())
    } elseif ($Raw) {
        $rawReplies = New-Object System.Collections.Generic.List[byte[]]
        foreach ($text in $RawReply) { $rawReplies.Add((ConvertFrom-EscapedResponse -Text $text)) }
        [void] $server.AddScript($serveRawSession).AddArgument($listener).AddArgument($rawReplies).AddArgument($transcript).AddArgument([bool] $RawReplyFirst).AddArgument($RawIdleMilliseconds).AddArgument($servedCertificate)
    } elseif ($Ldap) {
        $ldapEntries = @($LdapEntry | ForEach-Object { [System.Text.Encoding]::UTF8.GetString((ConvertFrom-EscapedResponse -Text $_)) })
        [void] $server.AddScript($serveLdapSession).AddArgument($listener).AddArgument($ldapOverrides).AddArgument($ldapEntries).AddArgument($transcript).AddArgument($tlsCertificate).AddArgument([bool] $Tls).AddArgument($LdapIdleMilliseconds).AddArgument($kerberosAcceptor).AddArgument($LdapGssapiSecurityLayers)
    } elseif ($Tftp) {
        [void] $server.AddScript($serveTftpSession).AddArgument($listener).AddArgument([byte[]] (ConvertFrom-EscapedResponse -Text $TftpData)).AddArgument([byte[]] (ConvertFrom-EscapedResponse -Text $TftpReply)).AddArgument($transcript).AddArgument($uploadedData).AddArgument($TftpIdleMilliseconds).AddArgument($ListenAddress)
    } elseif ($QuicInitial -or $DnsQuery) {
        [void] $server.AddScript($recordUdpDatagrams).AddArgument($listener).AddArgument($recordedDatagrams).AddArgument($ListenAddress)
    } else {
        [void] $server.AddScript($serveConnections).AddArgument($listener).AddArgument($responseBytes).AddArgument($Connections).AddArgument($ResponseDelayMilliseconds).AddArgument([bool] $Reset).AddArgument($RespondAfterBodyBytes).AddArgument($servedCertificate).AddArgument($HoldOpenMilliseconds).AddArgument([int] $servedTlsProtocols).AddArgument([bool] $CloseUnread).AddArgument([byte[]] (ConvertFrom-EscapedResponse -Text $InterimResponse)).AddArgument($ResponsesPerConnection)
    }
    if ($null -ne $server) { $serverRun = $server.BeginInvoke() }
    if ($null -ne $tlsRelay) { Connect-TlsRelay -Relay $tlsRelay -BackendPort $listener.LocalEndpoint.Port }

    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    if ($LibcurlWebSocket -or $LibcurlRtsp) {
        # The driver checks the library's pin again itself before it loads it.
        $startInfo.FileName = 'dotnet'
        $driverArguments = @('run', '--file', (Join-Path $PSScriptRoot $(if ($LibcurlRtsp) { 'FileBasedApps/Run-LibcurlRtspScript.cs' } else { 'FileBasedApps/Run-LibcurlWebSocketScript.cs' })), '--', '--library', $Libcurl) + @($CurlArgs)
        $startInfo.Arguments = (@($driverArguments | ForEach-Object { ConvertTo-CommandLineArgument -Argument $_ }) -join ' ')
        $startInfo.WorkingDirectory = $PSScriptRoot
    } else {
        $startInfo.FileName = $Curl
        $startInfo.Arguments = (@($CurlArgs | ForEach-Object { ConvertTo-CommandLineArgument -Argument $_ }) -join ' ')
        if ($ConfigFile.Count -gt 0) { $startInfo.WorkingDirectory = $OutDirectory }
    }
    foreach ($name in $kerberosClientEnvironment.Keys) { $startInfo.Environment[$name] = $kerberosClientEnvironment[$name] }
    foreach ($assignment in $CurlEnvironment) {
        $equals = $assignment.IndexOf('=')
        $startInfo.Environment[$assignment.Substring(0, $equals)] = $assignment.Substring($equals + 1)
    }
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true

    # The standard input writer takes the console's input encoding, whose UTF-8 byte order
    # mark would reach curl ahead of StandardInput; Latin-1 has none. Windows PowerShell 5.1
    # has no ProcessStartInfo.StandardInputEncoding to set instead.
    $consoleInputEncoding = [System.Console]::InputEncoding
    [System.Console]::InputEncoding = [System.Text.Encoding]::GetEncoding(28591)
    try {
        $curlClock = [System.Diagnostics.Stopwatch]::StartNew()
        $curlProcess = [System.Diagnostics.Process]::Start($startInfo)
    } finally {
        [System.Console]::InputEncoding = $consoleInputEncoding
    }
    try {
        $standardInputBytes = ConvertFrom-EscapedResponse -Text $StandardInput
        $curlProcess.StandardInput.BaseStream.Write($standardInputBytes, 0, $standardInputBytes.Length)
        $curlProcess.StandardInput.Close()
        $stdout = New-Object System.IO.MemoryStream
        $stderr = New-Object System.IO.MemoryStream
        # Both pipes drain at once, so curl never blocks on a full one.
        $stdoutCopy = $curlProcess.StandardOutput.BaseStream.CopyToAsync($stdout)
        $stderrCopy = $curlProcess.StandardError.BaseStream.CopyToAsync($stderr)
        $curlTimedOut = $false
        if ($CurlTimeoutMilliseconds -gt 0 -and -not $curlProcess.WaitForExit($CurlTimeoutMilliseconds)) {
            $curlTimedOut = $true
            $curlProcess.Kill()
        }
        $curlProcess.WaitForExit()
        $curlClock.Stop()
        [System.Threading.Tasks.Task]::WaitAll(@($stdoutCopy, $stderrCopy))
        $exitCode = if ($curlTimedOut) { 'killed' } else { $curlProcess.ExitCode }
    } finally {
        $curlProcess.Dispose()
    }

    $requests = @()
    if ($null -ne $server) {
        # A connection curl did not open would block the server forever; stopping the
        # listener ends the wait. Give an accepted connection a moment to finish first.
        [void] $serverRun.AsyncWaitHandle.WaitOne(2000)
        Stop-Listener
        $requests = $server.EndInvoke($serverRun)
        if ($server.Streams.Error.Count -gt 0) { throw $server.Streams.Error[0] }
    }
} finally {
    if ($null -ne $kerberosAcceptor) { Stop-KerberosAcceptor -AcceptorProcess $kerberosAcceptor }
    if ($null -ne $kerberosKdc) { Stop-KerberosTestKdc -KdcProcess $kerberosKdc }
    if ($null -ne $tlsRelay) { Stop-TlsRelay -Relay $tlsRelay }
    if ($null -ne $listener) { Stop-Listener }
    if ($null -ne $server) { $server.Dispose() }
    # The socket file outlives its socket; the script created it, so the script deletes it.
    if ($unixSocketFile -and (Test-Path -LiteralPath $unixSocketFile)) { Remove-Item -LiteralPath $unixSocketFile -Force }
    # Reset deletes the key container the PFX import created.
    if ($null -ne $tlsCertificate) { $tlsCertificate.Reset() }
}

$requestBytes = New-Object System.IO.MemoryStream
foreach ($request in $requests) {
    foreach ($bytes in $request) { $requestBytes.Write($bytes, 0, $bytes.Length) }
}

if ($DnsQuery) { [System.IO.File]::WriteAllBytes((Join-Path $OutDirectory 'datagrams.bin'), $recordedDatagrams.ToArray()) }
if (-not $NoServer -and -not $QuicInitial -and -not $DnsQuery) { [System.IO.File]::WriteAllBytes((Join-Path $OutDirectory 'request.bin'), $requestBytes.ToArray()) }
if (-not $NoServer -and $ResponsesPerConnection -gt 1) {
    $requestNumber = 0
    foreach ($request in $requests) {
        foreach ($bytes in $request) {
            $requestNumber++
            [System.IO.File]::WriteAllBytes((Join-Path $OutDirectory "request-$requestNumber.bin"), [byte[]] $bytes)
        }
    }
}
[System.IO.File]::WriteAllBytes((Join-Path $OutDirectory 'stdout.bin'), $stdout.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $OutDirectory 'stderr.txt'), $stderr.ToArray())
[System.IO.File]::WriteAllText((Join-Path $OutDirectory 'exitcode.txt'), [string] $exitCode, [System.Text.Encoding]::ASCII)
if ($Ftp -or $Tftp) {
    [System.IO.File]::WriteAllText((Join-Path $OutDirectory 'transcript.txt'), $transcript.ToString(), [System.Text.Encoding]::GetEncoding(28591))
    [System.IO.File]::WriteAllBytes((Join-Path $OutDirectory 'upload.bin'), $uploadedData.ToArray())
}
if ($Smtp -or $Imap -or $Pop3 -or $Raw -or $Ldap) {
    [System.IO.File]::WriteAllText((Join-Path $OutDirectory 'transcript.txt'), $transcript.ToString(), [System.Text.Encoding]::GetEncoding(28591))
}
if ($QuicInitial) {
    $datagramsPath = Join-Path $OutDirectory 'datagrams.bin'
    [System.IO.File]::WriteAllBytes($datagramsPath, $recordedDatagrams.ToArray())
    $decryptArguments = @('run', '--file', (Join-Path $PSScriptRoot 'FileBasedApps/Run-QuicInitialRecorder.cs'), '--', '--datagrams', $datagramsPath, '--clienthello', (Join-Path $OutDirectory 'clienthello.bin'), '--summary', (Join-Path $OutDirectory 'clienthello.txt'))
    & dotnet @decryptArguments | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Warning "Run-QuicInitialRecorder.cs exited ${LASTEXITCODE}: no version 1 Initial packet in datagrams.bin could be decrypted." }
}

Write-Host "curl exited $exitCode after $($curlClock.ElapsedMilliseconds) ms; fixtures written to $OutDirectory"
