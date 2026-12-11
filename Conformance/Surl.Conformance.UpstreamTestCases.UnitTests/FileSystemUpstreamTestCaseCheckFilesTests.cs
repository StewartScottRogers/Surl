namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class FileSystemUpstreamTestCaseCheckFilesTests
{
    [TestMethod]
    [TestCategory("Integration")]
    public void PrepareAndPostprocess_OnDisk_MakeDateAndRemoveTheDirectory()
    {
        var work = Directory.CreateTempSubdirectory("surl-check-");
        var files = new FileSystemUpstreamTestCaseCheckFiles();
        var workspace = new UpstreamTestCaseCheckWorkspace(
            files, work.FullName, new Dictionary<string, string>(StringComparer.Ordinal) { ["LOGDIR"] = "." }, new DnsUpstreamTestCaseHostResolver());
        var prepare = new UpstreamTestCasePrepareListingDirectoryAction("%LOGDIR/d");
        var readOnly = Path.Combine(work.FullName, "d", "rofile.txt");
        try
        {
            Assert.IsNull(prepare.Perform(workspace));

            Assert.IsTrue(files.DirectoryExists(Path.Combine(work.FullName, "d", "asubdir")));
            Assert.AreEqual(978264000, files.GetLastWriteTime(readOnly).ToUnixTimeSeconds());
            Assert.AreEqual(47, files.ReadAllBytes(readOnly).Length);
            Assert.IsTrue(File.GetAttributes(readOnly).HasFlag(FileAttributes.ReadOnly));
            prepare.CleanUp(workspace);
            Assert.IsFalse(File.GetAttributes(readOnly).HasFlag(FileAttributes.ReadOnly));

            files.MakeReadOnly(readOnly);
            files.MoveFile(Path.Combine(work.FullName, "d", "plainfile.txt"), Path.Combine(work.FullName, "moved"));
            Assert.IsTrue(files.FileExists(Path.Combine(work.FullName, "moved")));
            Assert.IsNull(new UpstreamTestCasePostprocessListingDirectoryAction("%LOGDIR/d", null, null).Perform(workspace));
            Assert.IsFalse(files.DirectoryExists(Path.Combine(work.FullName, "d")));
        }
        finally
        {
            prepare.CleanUp(workspace);
            work.Delete(recursive: true);
        }
    }
}
