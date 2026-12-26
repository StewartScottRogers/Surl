# Surl as a stand-in for a log collector

A test runs `surl` in place of the syslog server a program logs to, then reads what the program logged from
the message bus. The collector is decided by
[ADR-0232](../Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md); the general
page is [Surl as a stand-in for tests](Surl-As-A-Stand-In.md).

Each message is published, byte for byte and without its framing, to `syslog/<facility>/<severity>`, such as
`syslog/local0/error`, or to `syslog/malformed`. Nothing is answered. Nobody can log in over syslog, so a
`syslog` listen URL needs `--allow-anonymous`; `syslogs` needs a certificate and either `--cacert` or
`--allow-anonymous`.

## From the command line

Start the collector with the [control endpoint](Surl-As-A-Stand-In.md#the-control-endpoint-for-suites-not-written-in-net).
`control.token` holds any 32 or more visible characters of your choosing:

```
surl -v --allow-anonymous --control http://127.0.0.1:8081 --control-token-file control.token syslog://127.0.0.1:5514
```

### Windows (PowerShell 7)

The program under test logs one message over UDP. The test waits until it is published, then reads it:

```powershell
$program = [System.Net.Sockets.UdpClient]::new()
$message = [System.Text.Encoding]::UTF8.GetBytes('<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full')
$null = $program.Send($message, $message.Length, '127.0.0.1', 5514)
$program.Dispose()

$token = Get-Content control.token
$headers = @{ Authorization = "Bearer $token" }
$null = Invoke-RestMethod -Headers $headers "http://127.0.0.1:8081/v1/events/wait?kind=store_changed&name=syslog/local0/error&timeout_ms=10000"
(Invoke-RestMethod -Headers $headers http://127.0.0.1:8081/v1/topics/syslog%2Flocal0%2Ferror/log).records.text
```

It prints the message as sent.

### Linux (util-linux `logger`)

`--rfc5424=notime,notq,nohost` leaves out the time and host, so the message is the same every run:
`<131>1 - - backup 42 DISK - disk full`. Use `--tcp` for TCP, with `--octet-count` to frame by length.

```sh
logger --udp --server 127.0.0.1 --port 5514 --rfc5424=notime,notq,nohost -p local0.err -t backup --id=42 --msgid DISK "disk full"
auth="Authorization: Bearer $(cat control.token)"
curl -sS --fail-with-body -H "$auth" "http://127.0.0.1:8081/v1/events/wait?kind=store_changed&name=syslog/local0/error&timeout_ms=10000"
curl -sS --fail-with-body -H "$auth" "http://127.0.0.1:8081/v1/topics/syslog%2Flocal0%2Ferror/log"
```

### Over TLS

```
surl -v --self-signed --allow-anonymous --control http://127.0.0.1:8082 --control-token-file control.token syslogs://127.0.0.1:6514
```

A sender in PowerShell 7, framing the message by its length (59 bytes). It accepts any certificate, which is
for a throwaway one only:

```powershell
$connection = [System.Net.Sockets.TcpClient]::new('127.0.0.1', 6514)
$tls = [System.Net.Security.SslStream]::new($connection.GetStream(), $false, { $true })
$tls.AuthenticateAsClient('127.0.0.1')
$frame = [System.Text.Encoding]::UTF8.GetBytes('59 <131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full')
$tls.Write($frame)
$tls.Dispose()
$connection.Dispose()

$token = Get-Content control.token
$headers = @{ Authorization = "Bearer $token" }
$null = Invoke-RestMethod -Headers $headers "http://127.0.0.1:8082/v1/events/wait?kind=store_changed&name=syslog/local0/error&timeout_ms=10000"
(Invoke-RestMethod -Headers $headers http://127.0.0.1:8082/v1/topics/syslog%2Flocal0%2Ferror/log).records.text
```

rsyslog forwards to the same listen URL with `omfwd`, `StreamDriver="ossl"`, `StreamDriverMode="1"` and
`TCP_Framing="octet-counted"` (package `rsyslog-openssl`). `SyslogClientsSendToSurlTests` holds the whole
configuration it is run with, a client certificate and `--cacert` included.

## From a .NET test

No process and no token: `Surl.Api` starts the collector on port 0.

```csharp
const string Logged = "<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full";

var options = new SurlServerOptions { AllowAnonymous = true, AreExtensionsTurnedOn = true, RecordExchanges = true };
options.ListenUrls.Add("syslog://127.0.0.1:0");
await using var server = await SurlServer.StartAsync(options);

using (var program = new UdpClient())   // in a real test, the code under test logs here
{
    await program.SendAsync(Encoding.ASCII.GetBytes(Logged), "127.0.0.1", server.BoundUrls[0].Port);
}

await server.WaitForEventAsync(
    new SurlEventQuery { Kind = SurlEventKind.StoreChanged, Name = "syslog/local0/error" },
    TimeSpan.FromSeconds(30));
var log = await server.Messages.ReadLogAsync("syslog/local0/error");

Assert.AreEqual(Logged, Encoding.UTF8.GetString(log.Records.Single().Payload.Span));
```

Recipe: `StandInSyslogRecipeTests`.

## Reading it through another protocol

Add `mqtt5://127.0.0.1:0` (or any broker listen URL) and a subscriber to `syslog/#` receives every message as
it arrives; subscribe before the program logs
(`SurlServerTests.StartAsync_SyslogAndSyslogs_S2SentOverUdpTcpAndTlsReachesAnMqtt5SubscriberAndTheTopicLog`).
A message `surl` cannot read is still kept, on `syslog/malformed`, with the reason in the `syslog-malformed`
header.
