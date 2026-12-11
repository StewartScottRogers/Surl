using System.Globalization;
using System.Text;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The precheck of case 1683: writes <c>prefix.1</c> to <c>prefix.100</c>, each holding exactly the
/// bytes of <paramref name="Text"/>, no newline.
/// </summary>
/// <param name="Prefix">The path before the <c>.</c> and the number, as the line writes it.</param>
/// <param name="Text">What each file holds.</param>
public sealed record UpstreamTestCaseWriteNumberedFilesAction(string Prefix, string Text) : UpstreamTestCaseCheckAction
{
    internal const int Count = 100;

    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var bytes = Encoding.Latin1.GetBytes(Text);
        var prefix = workspace.FullPath(Prefix);
        foreach (var number in Enumerable.Range(1, Count))
        {
            workspace.Files.WriteAllBytes(string.Create(CultureInfo.InvariantCulture, $"{prefix}.{number}"), bytes);
        }

        return null;
    }
}
