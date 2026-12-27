# Surl as a stand-in for a cache

A test runs `surl` in place of the memcached server a program caches in: it seeds items before the program
runs and reads what the program cached afterwards, without speaking memcached. The server is decided by
[ADR-0234](../Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md), what
it answers is in the [requirement matrix](../Conformance/Extended/Memcached.md), and the general page is
[Surl as a stand-in for tests](Surl-As-A-Stand-In.md).

`memcached://` is TCP and `memcacheds://` TLS, both on port 11211 by default. A client logs in unless
`--allow-anonymous` is given. The items are held in memory, at most 64 MiB of them, none removed to make
room, and are apart from the Redis keys.

## From the command line

The commands below are PowerShell 7. Make a token for the
[control endpoint](Surl-As-A-Stand-In.md#the-control-endpoint-for-suites-not-written-in-net), then start the
cache with one item already in it:

```powershell
Set-Content control.token ([guid]::NewGuid().ToString('N'))
surl -v --allow-anonymous --control http://127.0.0.1:8081 --control-token-file control.token --seed "memcached:set_item;key=price:42;value=19.99" memcached://127.0.0.1:11211
```

### The program that caches

In a second terminal. It reads `price:42`, and on a miss for `price:7` works the price out and caches it for
five minutes. A real program uses its memcached client library here.

```powershell
$connection = [System.Net.Sockets.TcpClient]::new('127.0.0.1', 11211)
$reader = [System.IO.StreamReader]::new($connection.GetStream())
$writer = [System.IO.StreamWriter]::new($connection.GetStream())
$writer.NewLine = "`r`n"
$writer.AutoFlush = $true

function Get-Cached([string]$key) {
    $writer.WriteLine("get $key")
    if ($reader.ReadLine() -eq 'END') { return $null }
    $value = $reader.ReadLine()
    $null = $reader.ReadLine()
    $value
}

foreach ($key in 'price:42', 'price:7') {
    $price = Get-Cached $key
    if ($null -ne $price) {
        "$key is cached: $price"
        continue
    }

    $writer.WriteLine("set $key 0 300 4")
    $writer.WriteLine('5.00')
    "$key was worked out, and the cache answered $($reader.ReadLine())"
}

$connection.Dispose()
```

It prints:

```
price:42 is cached: 19.99
price:7 was worked out, and the cache answered STORED
```

### The test that reads and seeds from outside

In a third terminal, in the folder that holds `control.token`. The store is named `memcached`, and its
operations are `set_item`, `read_item` and `list_items`; a key and a value travel as base64.

```powershell
$headers = @{ Authorization = "Bearer $(Get-Content control.token)" }
function Invoke-Cache([string]$operation, [hashtable]$arguments) {
    $call = @{ Method = 'Post'; Headers = $headers; ContentType = 'application/json' }
    $call.Uri = "http://127.0.0.1:8081/v1/stores/memcached/operations/$operation"
    $call.Body = @{ arguments = $arguments } | ConvertTo-Json
    (Invoke-RestMethod @call).result
}
function ConvertTo-Base64([string]$text) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text)) }
function ConvertFrom-Base64([string]$text) { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($text)) }

$item = Invoke-Cache read_item @{ key = ConvertTo-Base64 'price:7' }
"$(ConvertFrom-Base64 $item.value), flags $($item.flags)"
(Invoke-Cache list_items @{ pattern = 'price:*' }).items | ForEach-Object { ConvertFrom-Base64 $_.key }
$null = Invoke-Cache set_item @{ key = ConvertTo-Base64 'price:9'; value = ConvertTo-Base64 '1.50' }
(Invoke-Cache list_items @{ pattern = 'price:*' }).items.Count
$null = Invoke-RestMethod -Method Post -Headers $headers http://127.0.0.1:8081/v1/reset
(Invoke-Cache list_items @{ pattern = 'price:*' }).items.Count
```

It prints the price the program cached, the two keys, three items after the seed, and no item after the
reset:

```
5.00, flags 0
price:42
price:7
3
0
```

The reset empties the cache of `price:42` too: a `--seed` item comes back only when the seed says
`keep_on_reset=true`.

### With a login and TLS

Stop the server and start one that asks for a login, over TLS with a throwaway certificate:

```powershell
surl -v --self-signed -u alice:s3cret memcacheds://127.0.0.1:11211
```

A memcached text client logs in by storing the user name, a space and the password under any key; `auth` is
the usual one. This one accepts any certificate, which is for a throwaway one only:

```powershell
$connection = [System.Net.Sockets.TcpClient]::new('127.0.0.1', 11211)
$tls = [System.Net.Security.SslStream]::new($connection.GetStream(), $false, { $true })
$tls.AuthenticateAsClient('127.0.0.1')
$reader = [System.IO.StreamReader]::new($tls)
$writer = [System.IO.StreamWriter]::new($tls)
$writer.NewLine = "`r`n"
$writer.AutoFlush = $true

$writer.WriteLine('get greeting')
$reader.ReadLine()
$writer.WriteLine('set auth 0 0 12')
$writer.WriteLine('alice s3cret')
$reader.ReadLine()
$writer.WriteLine('get greeting')
$reader.ReadLine()
$connection.Dispose()
```

It prints:

```
CLIENT_ERROR unauthenticated
STORED
END
```

Over `memcached://` the password would cross in clear text, so the login is refused there unless
`--allow-plaintext-auth` is given.

## From a .NET test

No process and no token: `Surl.Api` starts the cache on port 0.

```csharp
var options = new SurlServerOptions
{
    AllowAnonymous = true,
    AreExtensionsTurnedOn = true,
    MemcachedItems = [new SurlMemcachedSeed("price:42", "19.99")],
};
options.ListenUrls.Add("memcached://127.0.0.1:0");
await using var server = await SurlServer.StartAsync(options);

// The code under test runs here, against 127.0.0.1 and server.BoundUrls[0].Port.

var cached = await server.MemcachedItems.GetAsync("price:7");   // cached.Text, cached.Info.ExpiresAt
var page = await server.MemcachedItems.ListAsync("price:*");    // every price, without the values
```

Recipe: `StandInMemcachedRecipeTests`. The `Surl.Api` README lists every member.

## Making the cache fail

`--fault` (`SurlServerOptions.Faults`) makes the server delay, drop the connection, refuse a login, answer
`SERVER_ERROR` or report that it is out of memory: see [Faults](Surl-As-A-Stand-In.md#faults).

## Client libraries proven against it

libmemcached, through PHP's `Memcached` class, and Perl's `Cache::Memcached::Fast` each log in, store, read,
read several keys at once, use `cas`, count, set expiry times and are refused with a wrong password, over TCP
and, through `stunnel4`, over TLS (`MemcachedClientsMeetSurlTests`, run on Linux in CI). Neither library
speaks TLS itself.
