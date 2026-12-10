namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// <c>test613.pl postprocess</c>: removes the directory <c>prepare</c> made - failing when it is
/// missing or holds anything else - then either checks a file's last-write time or rewrites the
/// listing curl saved into the canonical form the case's <c>&lt;datacheck&gt;</c> expects.
/// </summary>
/// <param name="Directory">The directory, as the line writes it.</param>
/// <param name="File">The listing or dated file, as the line writes it, or <see langword="null"/>.</param>
/// <param name="Seconds">The Unix time <paramref name="File"/> must be dated, or <see langword="null"/>.</param>
public sealed record UpstreamTestCasePostprocessListingDirectoryAction(string Directory, string? File, long? Seconds)
    : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var directory = workspace.FullPath(Directory);
        RemovePreparedEntries(workspace.Files, directory);
        if (!workspace.Files.DirectoryExists(directory))
        {
            return $"postprocess {directory}: not a directory";
        }

        workspace.Files.DeleteEmptyDirectory(directory);

        return File is null ? null : CheckOrRewrite(workspace.Files, workspace.FullPath(File));
    }

    private static void RemovePreparedEntries(IUpstreamTestCaseCheckFiles files, string directory)
    {
        var readOnly = Path.Combine(directory, UpstreamTestCasePrepareListingDirectoryAction.ReadOnlyFile);
        IgnoreFailure(() => files.MakeWritable(readOnly));
        IgnoreFailure(() => files.DeleteFile(readOnly));
        IgnoreFailure(() => files.DeleteFile(Path.Combine(directory, UpstreamTestCasePrepareListingDirectoryAction.EmptyFile)));
        // Case 614's chmod 444 marks plainfile.txt read-only, which Windows will not delete (BL-2363).
        var plain = Path.Combine(directory, UpstreamTestCasePrepareListingDirectoryAction.PlainFile);
        IgnoreFailure(() => files.MakeWritable(plain));
        IgnoreFailure(() => files.DeleteFile(plain));
        IgnoreFailure(() => files.DeleteEmptyDirectory(Path.Combine(directory, UpstreamTestCasePrepareListingDirectoryAction.Subdirectory)));
    }

    // The script ignores each of these failing: what is left then fails the directory's removal.
    private static void IgnoreFailure(Action remove)
    {
        try
        {
            remove();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private string? CheckOrRewrite(IUpstreamTestCaseCheckFiles files, string path)
    {
        var exists = files.FileExists(path);
        if (Seconds is { } seconds)
        {
            return exists && files.GetLastWriteTime(path).ToUnixTimeSeconds() == seconds
                ? null
                : $"postprocess: {path} is missing or not dated {seconds}";
        }

        var listing = exists ? files.ReadAllBytes(path) : [];
        if (listing.Length > 0)
        {
            files.WriteAllBytes(path, UpstreamTestCaseSftpListing.Canonicalise(listing));
        }

        return null;
    }
}
