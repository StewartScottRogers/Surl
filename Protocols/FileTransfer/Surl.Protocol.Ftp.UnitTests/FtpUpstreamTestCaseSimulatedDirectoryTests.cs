using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The <c>/fully_simulated</c> directories of upstream's FTP test server, which its wildcard cases
/// 574, 575, 576, 1113 and 1114 list and download: the expected bytes are what
/// <c>tests/directories.pm</c> at tag <c>curl-8_21_0</c> writes.
/// </summary>
[TestClass]
public sealed class FtpUpstreamTestCaseSimulatedDirectoryTests
{
    private const string PassiveReply = "229 Entering Extended Passive Mode (|||50100|)\r\n";
    private const string Changed = "250 Directory changed\r\n";
    private const string TransferComplete = "226 Transfer complete\r\n";
    private const string CaseData = "the case's data\n";

    private const string RootListing =
        "drwxrwxrwx    4 ftp-default ftp-default   20480 Apr 27  5:12 .\r\n" +
        "drwxrwxrwx    4 ftp-default ftp-default   20480 Apr 23  3:12 ..\r\n" +
        "drwx--x--x   11 ftp-default ftp-default    4096 Nov 01  2008 DOS\r\n" +
        "drwx--x--x   11 ftp-default ftp-default    4096 Nov 01  2008 UNIX\r\n";

    private const string UnixListing =
        "drwxrwxrwx    4 ftp-default ftp-default   20480 Apr 27  5:12 .\r\n" +
        "drwxrwxrwx    4 ftp-default ftp-default   20480 Apr 23  3:12 ..\r\n" +
        "-r--r--r--    1 ftp-default ftp-default      38 Jan 11 10:00 chmod1\r\n" +
        "-rw-rw-rw-    1 ftp-default ftp-default      38 Feb  1  8:00 chmod2\r\n" +
        "-rwxrwxrwx    1 ftp-default ftp-default      38 Feb  1  8:00 chmod3\r\n" +
        "d--S--S--t    1 ftp-default ftp-default    4096 May  4  4:31 chmod4\r\n" +
        "d--s--s--T    1 ftp-default ftp-default    4096 May  4  4:31 chmod5\r\n" +
        "-rw-r--r--    1 ftp-default ftp-default       0 Apr 27 11:01 empty_file.dat\r\n" +
        "-rw-r--r--    1 ftp-default ftp-default      35 Apr 27 11:01 file.txt\r\n" +
        "lrwxrwxrwx    1 ftp-default ftp-default       0 Jan  6  4:42 link -> file.txt\r\n" +
        "lrwxrwxrwx    1 ftp-default ftp-default       0 Jan  6  4:45 link_absolute -> /data/ftp/file.txt\r\n" +
        "drwxrwxrwx    4 ftp-default ftp-default    4096 Jan 23  2:05 .NeXT\r\n" +
        "-rw-r--r--    1 ftp-default ftp-default      47 Apr 27 11:01 someothertext.txt\r\n" +
        "drwxr-xrwx    2 ftp-default ftp-default    4096 Apr 23  3:12 weirddir.txt\r\n";

    private const string DosListing =
        "04-27-10  05:12AM       <DIR>          .\r\n" +
        "04-23-10  03:12AM       <DIR>          ..\r\n" +
        "01-11-10  10:00AM                   38 chmod1\r\n" +
        "02-01-10  08:00AM                   38 chmod2\r\n" +
        "02-01-10  08:00AM                   38 chmod3\r\n" +
        "05-04-10  04:31AM       <DIR>          chmod4\r\n" +
        "05-04-10  04:31AM       <DIR>          chmod5\r\n" +
        "04-27-10  11:01AM                    0 empty_file.dat\r\n" +
        "04-27-10  11:01AM                   35 file.txt\r\n" +
        "01-23-05  02:05AM       <DIR>          .NeXT\r\n" +
        "04-27-10  11:01AM                   47 someothertext.txt\r\n" +
        "04-23-10  03:12AM       <DIR>          weirddir.txt\r\n";

    private static readonly IPEndPoint PassiveEndPoint = new(IPAddress.Loopback, 50100);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("CWD fully_simulated\r\n", RootListing, DisplayName = "The simulated root")]
    [DataRow("CWD fully_simulated\r\nCWD UNIX\r\n", UnixListing, DisplayName = "Entered one directory at a time, as curl does")]
    [DataRow("CWD fully_simulated/DOS\r\n", DosListing, DisplayName = "Entered in one path")]
    [DataRow("CWD fully_simulated/UNIX/\r\n", UnixListing, DisplayName = "A trailing slash")]
    [DataRow("CWD fully_simulated\r\nCWD test-574\r\n", RootListing, DisplayName = "test-N changes no directory")]
    [DataRow("CWD elsewhere\r\nCWD /\r\nCWD fully_simulated\r\n", RootListing, DisplayName = "/ returns to the root")]
    [DataRow("CWD elsewhere\r\nXCWD /fully_simulated\r\n", RootListing, DisplayName = "A leading slash starts from the root")]
    [DataRow("CWD fully_simulated\r\nCWD nothing\r\nCWD ..\r\n", RootListing, DisplayName = ".. leaves a directory")]
    [DataRow("CWD ..\r\nCWD fully_simulated\r\n", RootListing, DisplayName = ".. at the root stays there")]
    [DataRow("CWD fully_simulated\r\nCWD test-x\r\n", "", DisplayName = "test- with no number is a directory")]
    [DataRow("CWD fully_simulated/UNIX/_\r\nCWD ..\r\n", "", DisplayName = ".. leaves a name ending in neither letter nor digit")]
    [DataRow("CWD fully_simulated\r\nCWD nothing\r\n", "", DisplayName = "A simulated directory upstream has no list for is empty")]
    [DataRow("CWD elsewhere\r\n", CaseData, DisplayName = "Any other directory lists the case's data")]
    [DataRow("CWD elsewhere\r\nCWD fully_simulated\r\n", CaseData, DisplayName = "fully_simulated below another directory is not simulated")]
    public async Task List_SendsTheListingOfTheDirectoryEntered(string changes, string listing)
    {
        var dataConnection = new InMemoryConnection([]);

        var (written, _) = await ServeAsync(changes + "EPSV\r\nLIST\r\n", Passive(dataConnection));

        var changed = string.Concat(Enumerable.Repeat(Changed, changes.Count(character => character == '\n')));
        Assert.AreEqual(Greeting + changed + PassiveReply + "150 Opening data connection for directory listing\r\n" + TransferComplete, written);
        Assert.AreEqual(listing, Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("UNIX", "chmod1", "This file should have permissions 444\n")]
    [DataRow("UNIX", "chmod2", "This file should have permissions 666\n")]
    [DataRow("UNIX", "chmod3", "This file should have permissions 777\n")]
    [DataRow("UNIX", "chmod4", "This file should have permissions 001\n", DisplayName = "A directory with content is sent, as upstream sends it")]
    [DataRow("UNIX", "empty_file.dat", "")]
    [DataRow("UNIX", "file.txt", "This is content of file \"file.txt\"\n")]
    [DataRow("DOS", "someothertext.txt", "Some junk ;-) This file does not really exist.\n")]
    [DataRow("DOS", "chmod5", "This file should have permissions 110\n")]
    public async Task Retr_SendsTheSimulatedFile(string directory, string file, string content)
    {
        var dataConnection = new InMemoryConnection([]);

        var (written, _) = await ServeAsync($"CWD fully_simulated/{directory}\r\nEPSV\r\nRETR {file}\r\n", Passive(dataConnection));

        Assert.AreEqual(
            Greeting + Changed + PassiveReply + $"150 Opening data connection for {file} ({content.Length} bytes)\r\n" + TransferComplete,
            written);
        Assert.AreEqual(content, Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("missing", DisplayName = "No such name")]
    [DataRow("weirddir.txt", DisplayName = "A directory with no content")]
    public async Task Retr_WhatIsNoSimulatedFile_Answers550(string file)
    {
        var (written, _) = await ServeAsync($"CWD fully_simulated/UNIX\r\nEPSV\r\nRETR {file}\r\n", Passive(new InMemoryConnection([])));

        Assert.AreEqual(Greeting + Changed + PassiveReply + "550 No such file\r\n", written);
    }

    [TestMethod]
    [DataRow("UNIX", "file.txt", "213 35")]
    [DataRow("UNIX", "empty_file.dat", "213 0")]
    [DataRow("UNIX", "link -> file.txt", "213 0", DisplayName = "A link has no content")]
    [DataRow("DOS", "weirddir.txt", "550 No such file")]
    [DataRow("DOS", "135", "550 No such file", DisplayName = "The case's parts are not asked")]
    [DataRow("nothing", "file.txt", "550 No such file", DisplayName = "A directory upstream has no list for")]
    public async Task Size_IsTheSimulatedFilesLength(string directory, string file, string reply)
    {
        var (written, _) = await ServeAsync($"CWD fully_simulated/{directory}\r\nSIZE {file}\r\n");

        Assert.AreEqual(Greeting + Changed + reply + "\r\n", written);
    }

    [TestMethod]
    public async Task ANewConnection_StartsOutsideTheSimulatedDirectories()
    {
        var replies = Replies();
        await ServeAsync(replies, "CWD fully_simulated\r\n");

        var (written, _) = await ServeAsync(replies, "SIZE 135\r\n", null);

        Assert.AreEqual(Greeting + $"213 {CaseData.Length}\r\n", written);
    }

    private static FtpUpstreamTestCaseReplies Replies() =>
        new(new Dictionary<string, byte[]> { ["data"] = Encoding.Latin1.GetBytes(CaseData) }, []);

    private static InMemoryDataConnections Passive(IConnection dataConnection) =>
        new InMemoryDataConnections().ScriptPassiveListener(PassiveEndPoint, dataConnection);

    private static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private Task<(string Written, InMemoryConnection Connection)> ServeAsync(
        string commands, IDataConnectionOpener? dataConnections = null) =>
        ServeAsync(Replies(), commands, dataConnections);

    private async Task<(string Written, InMemoryConnection Connection)> ServeAsync(
        FtpUpstreamTestCaseReplies replies, string commands, IDataConnectionOpener? dataConnections = null)
    {
        var connection = new InMemoryConnection(Ascii(commands));
        var context = Context(new ManualTimeProvider(), TestContext.CancellationToken, dataConnections: dataConnections);

        await new FtpUpstreamTestCaseServer(replies, new AnonymousAuthenticationPolicy()).ServeAsync(connection, context);

        return (Latin1(connection.WrittenBytes), connection);
    }
}
