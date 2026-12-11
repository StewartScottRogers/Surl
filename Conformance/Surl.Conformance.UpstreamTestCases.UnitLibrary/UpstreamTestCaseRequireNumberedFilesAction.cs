using System.Globalization;
using System.Text;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The postcheck of case 1683: passes when each of <c>prefix.1</c> to <c>prefix.100</c> exists and
/// its whole content is exactly <paramref name="Text"/>.
/// </summary>
/// <param name="Prefix">The path before the <c>.</c> and the number, as the line writes it.</param>
/// <param name="Text">What each file must hold.</param>
public sealed record UpstreamTestCaseRequireNumberedFilesAction(string Prefix, string Text) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var expected = Encoding.Latin1.GetBytes(Text);
        var prefix = workspace.FullPath(Prefix);
        foreach (var number in Enumerable.Range(1, UpstreamTestCaseWriteNumberedFilesAction.Count))
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"{prefix}.{number}");
            if (!workspace.Files.FileExists(path) || !workspace.Files.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
            {
                return $"incorrect {path}";
            }
        }

        return null;
    }
}
