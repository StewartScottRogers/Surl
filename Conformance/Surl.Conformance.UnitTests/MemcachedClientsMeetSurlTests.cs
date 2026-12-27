using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Surl.Api;
using Surl.Output;

namespace Surl.Conformance;

/// <summary>
/// Two memcached client libraries that are not Surl's work against a <see cref="SurlServer"/> (ADR-0234 decision 13):
/// libmemcached through PHP's <c>Memcached</c> class, and Perl's <c>Cache::Memcached::Fast</c>. Each logs in by storing
/// <c>alice s3cret</c> under the key <c>auth</c>, then does the same things and prints the same lines. Neither speaks
/// TLS, so over <c>memcacheds</c> <c>stunnel4</c> in client mode stands in front of Surl, which carries the library's
/// bytes across Surl's TLS and proves nothing about a library's TLS. The clients are live clients only: the expected
/// lines follow from the shared memcached specification and memcached 1.6.39. Inconclusive where a program or module is
/// not installed, never passed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class MemcachedClientsMeetSurlTests
{
    private const string UserName = "alice";
    private const string Password = "s3cret";
    private const string WrongPassword = "wrong";

    // What a program prints when every step is answered as the specification says.
    private const string EveryStepAnswered =
        """
        login yes
        seeded from the test
        store yes
        read hello
        several greeting=hello,second=world
        cas yes
        cas with the old number no
        read after cas changed
        incr 14
        decr 0
        touch with a past time yes
        read after touch none
        store with a past time yes
        read after that none
        server 1.6.39
        """;

    private const string RefusedLogin =
        """
        login no
        seeded none
        """;

    // php -r <program> -- <port> <password>
    // cas is called without its expiration argument, then touch gives the item its hour. php-memcached 3.1.5 as
    // packaged for PHP 8 (Ubuntu 22.04) throws a TypeError for every cas that passes one (ADR-0234 amendment 4).
    private const string LibmemcachedProgram =
        """
        $memcached = new Memcached();
        $memcached->addServer('127.0.0.1', (int) $argv[1]);
        function report($name, $value) { echo $name, ' ', $value, "\n"; }
        function yes($done) { return $done ? 'yes' : 'no'; }
        function read($value) { return $value === false ? 'none' : $value; }

        $loggedIn = $memcached->set('auth', 'alice ' . $argv[2]);
        report('login', yes($loggedIn));
        if (!$loggedIn) {
            report('seeded', read($memcached->get('seeded')));
            exit(0);
        }
        report('seeded', read($memcached->get('seeded')));
        report('store', yes($memcached->set('greeting', 'hello', 3600)));
        report('read', read($memcached->get('greeting')));
        $memcached->set('second', 'world');
        $found = $memcached->getMulti(['greeting', 'second', 'absent']);
        ksort($found);
        report('several', implode(',', array_map(fn ($key) => "$key=$found[$key]", array_keys($found))));
        $entry = $memcached->get('greeting', null, Memcached::GET_EXTENDED);
        report('cas', yes($memcached->cas($entry['cas'], 'greeting', 'changed')));
        report('cas with the old number', yes($memcached->cas($entry['cas'], 'greeting', 'lost')));
        report('read after cas', read($memcached->get('greeting')));
        $memcached->touch('greeting', 3600);
        $memcached->set('visits', '9');
        report('incr', read($memcached->increment('visits', 5)));
        report('decr', read($memcached->decrement('visits', 100)));
        $memcached->set('brief', 'x', 3600);
        report('touch with a past time', yes($memcached->touch('brief', 2592001)));
        report('read after touch', read($memcached->get('brief')));
        report('store with a past time', yes($memcached->set('past', 'x', 2592001)));
        report('read after that', read($memcached->get('past')));
        report('server', implode(',', $memcached->getVersion()));
        """;

    // perl -e <program> <port> <password>
    private const string CacheMemcachedFastProgram =
        """
        use strict;
        use warnings;
        use Cache::Memcached::Fast;

        my ($port, $password) = @ARGV;
        my $memcached = Cache::Memcached::Fast->new(
            { servers => ["127.0.0.1:$port"], connect_timeout => 10, io_timeout => 10 });
        sub report { my ($name, $value) = @_; print "$name $value\n"; }
        sub yes { return $_[0] ? 'yes' : 'no'; }
        sub text { return defined $_[0] ? $_[0] : 'none'; }
        sub number { return defined $_[0] ? $_[0] + 0 : 'none'; }

        my $logged_in = $memcached->set('auth', "alice $password");
        report('login', yes($logged_in));
        if (!$logged_in) {
            report('seeded', text($memcached->get('seeded')));
            exit 0;
        }
        report('seeded', text($memcached->get('seeded')));
        report('store', yes($memcached->set('greeting', 'hello', 3600)));
        report('read', text($memcached->get('greeting')));
        $memcached->set('second', 'world');
        my $found = $memcached->get_multi('greeting', 'second', 'absent');
        report('several', join(',', map { "$_=$found->{$_}" } sort keys %$found));
        my $entry = $memcached->gets('greeting');
        report('cas', yes($memcached->cas('greeting', $entry->[0], 'changed', 3600)));
        report('cas with the old number', yes($memcached->cas('greeting', $entry->[0], 'lost', 3600)));
        report('read after cas', text($memcached->get('greeting')));
        $memcached->set('visits', '9');
        report('incr', number($memcached->incr('visits', 5)));
        report('decr', number($memcached->decr('visits', 100)));
        $memcached->set('brief', 'x', 3600);
        report('touch with a past time', yes($memcached->touch('brief', 2592001)));
        report('read after touch', text($memcached->get('brief')));
        report('store with a past time', yes($memcached->set('past', 'x', 2592001)));
        report('read after that', text($memcached->get('past')));
        report('server', join(',', values %{ $memcached->server_versions }));
        """;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(60);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(120000)]
    [DataRow(false, DisplayName = "memcached, TCP")]
    [DataRow(true, DisplayName = "memcacheds, TLS through stunnel4")]
    public async Task Libmemcached_LogsInAndUsesTheCache(bool overTls)
    {
        await RequireLibmemcachedAsync();

        await LogInAndUseTheCacheAsync(overTls, port => ["php", "-r", LibmemcachedProgram, "--", port, Password]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(120000)]
    [DataRow(false, DisplayName = "memcached, TCP")]
    [DataRow(true, DisplayName = "memcacheds, TLS through stunnel4")]
    public async Task CacheMemcachedFast_LogsInAndUsesTheCache(bool overTls)
    {
        await RequireCacheMemcachedFastAsync();

        await LogInAndUseTheCacheAsync(overTls, port => ["perl", "-e", CacheMemcachedFastProgram, port, Password]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(120000)]
    [DataRow(false, DisplayName = "memcached, TCP")]
    [DataRow(true, DisplayName = "memcacheds, TLS through stunnel4")]
    public async Task Libmemcached_WithAWrongPassword_IsRefused(bool overTls)
    {
        await RequireLibmemcachedAsync();

        await AssertRefusedAsync(overTls, port => ["php", "-r", LibmemcachedProgram, "--", port, WrongPassword]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(120000)]
    [DataRow(false, DisplayName = "memcached, TCP")]
    [DataRow(true, DisplayName = "memcacheds, TLS through stunnel4")]
    public async Task CacheMemcachedFast_WithAWrongPassword_IsRefused(bool overTls)
    {
        await RequireCacheMemcachedFastAsync();

        await AssertRefusedAsync(overTls, port => ["perl", "-e", CacheMemcachedFastProgram, port, WrongPassword]);
    }

    private async Task LogInAndUseTheCacheAsync(bool overTls, Func<string, string[]> commandFor)
    {
        using var log = new StringWriter();
        await using var server = await StartAsync(overTls, log);
        var before = DateTimeOffset.UtcNow;

        var printed = await RunClientAsync(server, overTls, commandFor);

        Assert.AreEqual(EveryStepAnswered.ReplaceLineEndings("\n"), printed);
        var greeting = await server.MemcachedItems.GetAsync("greeting", TestContext.CancellationToken);
        Assert.AreEqual("changed", greeting.Text);
        Assert.IsNotNull(greeting.Info.ExpiresAt);
        Assert.IsGreaterThan(before.AddMinutes(30), greeting.Info.ExpiresAt.Value);
        Assert.IsLessThan(before.AddMinutes(90), greeting.Info.ExpiresAt.Value);
        // decr stores a shorter number padded with spaces to the old length (the specification's R10).
        Assert.AreEqual("0 ", (await server.MemcachedItems.GetAsync("visits", TestContext.CancellationToken)).Text);
        await AssertTheLoginIsStoredNowhereAsync(server, log);
    }

    private async Task AssertRefusedAsync(bool overTls, Func<string, string[]> commandFor)
    {
        using var log = new StringWriter();
        await using var server = await StartAsync(overTls, log);

        var printed = await RunClientAsync(server, overTls, commandFor);

        Assert.AreEqual(RefusedLogin.ReplaceLineEndings("\n"), printed);
        Assert.Contains(
            "CLIENT_ERROR authentication failure\r\n",
            string.Concat(server.Exchanges.Select(exchange => Encoding.ASCII.GetString(exchange.Sent))));
        await AssertTheLoginIsStoredNowhereAsync(server, log);
    }

    // The login is no item, and the server's verbose log masks it. The exchange record keeps the bytes as they crossed
    // the connection (ADR-0182 decision 4), so it is not asked.
    private async Task AssertTheLoginIsStoredNowhereAsync(SurlServer server, StringWriter log)
    {
        var items = await server.MemcachedItems.ListAsync("auth", cancellationToken: TestContext.CancellationToken);
        Assert.IsEmpty(items.Items);

        // Stopping the server first leaves nothing still writing to the log.
        await server.DisposeAsync();
        var written = log.ToString();
        Assert.Contains("set auth 0 0 ****", written);
        Assert.DoesNotContain(Password, written);
    }

    // Over TLS no --allow-plaintext-auth is given: the login is accepted because the connection is TLS.
    private async Task<SurlServer> StartAsync(bool overTls, TextWriter log)
    {
        var options = new SurlServerOptions
        {
            Accounts = { new SurlAccount(UserName, Password) },
            AreExtensionsTurnedOn = true,
            RecordExchanges = true,
            AllowPlaintextAuthentication = !overTls,
            SelfSigned = overTls,
            Log = TextWriter.Synchronized(log),
            LogLevel = LogLevel.Verbose,
            MemcachedItems = [new SurlMemcachedSeed("seeded", "from the test")],
        };
        options.ListenUrls.Add($"{(overTls ? "memcacheds" : "memcached")}://127.0.0.1:0");
        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private async Task<string> RunClientAsync(SurlServer server, bool overTls, Func<string, string[]> commandFor)
    {
        using var tunnel = overTls ? await StartStunnelAsync(server.BoundUrls[0].Port) : null;
        var command = commandFor($"{tunnel?.Port ?? server.BoundUrls[0].Port}");

        var (exitCode, output, error) = await RunAsync(command[0], command[1..]);

        TestContext.WriteLine($"{command[0]} printed:\n{output}{error}");
        Assert.AreEqual(0, exitCode, error);
        return output.TrimEnd('\n');
    }

    private async Task RequireLibmemcachedAsync()
    {
        await RequireAsync("php", ["-r", "exit(class_exists('Memcached') ? 0 : 1);"], "PHP's Memcached class (php-memcached)");
        var about = await RunAsync("php", ["--ri", "memcached"]);
        TestContext.WriteLine(about.Output);
    }

    private async Task RequireCacheMemcachedFastAsync()
    {
        await RequireAsync("perl", ["-MCache::Memcached::Fast", "-e", "1"], "Cache::Memcached::Fast (libcache-memcached-fast-perl)");
        var about = await RunAsync(
            "perl", ["-MCache::Memcached::Fast", "-e", "print \"Cache::Memcached::Fast $Cache::Memcached::Fast::VERSION, perl $^V\""]);
        TestContext.WriteLine(about.Output);
    }

    private async Task RequireAsync(string program, string[] arguments, string what)
    {
        try
        {
            var (exitCode, _, error) = await RunAsync(program, arguments);
            if (exitCode != 0)
            {
                Assert.Inconclusive($"{what} is not installed: {error}");
            }
        }
        catch (Win32Exception)
        {
            Assert.Inconclusive($"{program} is not installed.");
        }
    }

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(string program, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(start)!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        limit.CancelAfter(WaitLimit);
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        try
        {
            await process.WaitForExitAsync(limit.Token);
            return (process.ExitCode, await output, await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    // stunnel4 in client mode, listening on a free loopback port and connecting on to Surl with TLS. It verifies no
    // certificate. Ready once it takes a connection.
    private async Task<Stunnel> StartStunnelAsync(int surlPort)
    {
        var port = FreeLoopbackPort();
        var folder = Directory.CreateTempSubdirectory("surl-stunnel-");
        var configuration = Path.Combine(folder.FullName, "stunnel.conf");
        await File.WriteAllTextAsync(
            configuration,
            $"""
            foreground = yes
            pid =
            client = yes

            [memcached]
            accept = 127.0.0.1:{port}
            connect = 127.0.0.1:{surlPort}

            """,
            TestContext.CancellationToken);
        var start = new ProcessStartInfo("stunnel4", [configuration]) { RedirectStandardError = true };
        Process process;
        try
        {
            process = Process.Start(start)!;
        }
        catch (Win32Exception)
        {
            folder.Delete(recursive: true);
            Assert.Inconclusive("stunnel4 is not installed.");
            throw;
        }

        var tunnel = new Stunnel(process, process.StandardError.ReadToEndAsync(CancellationToken.None), folder, port);
        await WaitUntilItListensAsync(tunnel);
        return tunnel;
    }

    private async Task WaitUntilItListensAsync(Stunnel tunnel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        limit.CancelAfter(WaitLimit);
        while (true)
        {
            Assert.IsFalse(tunnel.Process.HasExited, tunnel.Process.HasExited ? await tunnel.Error : string.Empty);
            using var probe = new TcpClient();
            try
            {
                await probe.ConnectAsync(IPAddress.Loopback, tunnel.Port, limit.Token);
                return;
            }
            catch (SocketException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
            }
        }
    }

    private static int FreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed record Stunnel(Process Process, Task<string> Error, DirectoryInfo Folder, int Port) : IDisposable
    {
        public void Dispose()
        {
            if (!Process.HasExited)
            {
                Process.Kill();
                Process.WaitForExit();
            }

            Process.Dispose();
            Folder.Delete(recursive: true);
        }
    }
}
