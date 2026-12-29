using System.Globalization;

namespace Surl.Networking;

/// <summary>
/// The friendly name of a certificate Surl added to the user's intermediate store: it says that Surl added
/// it and which <see cref="ServedIntermediateOwner"/>s serve it (ADR-0238). Any other friendly name, or none,
/// means the certificate is not Surl's.
/// </summary>
internal static class ServedIntermediateMark
{
    private const string Prefix = "Surl served intermediate, in use by ";

    /// <summary>The friendly name naming <paramref name="owners"/>.</summary>
    /// <param name="owners">At least one owner.</param>
    /// <returns>The friendly name.</returns>
    public static string Write(IEnumerable<ServedIntermediateOwner> owners) =>
        Prefix + string.Join(
            ' ', owners.Select(owner => string.Create(CultureInfo.InvariantCulture, $"{owner.ProcessId}/{owner.StartTicks}/{owner.LeasesId}")));

    /// <summary>The owners <paramref name="friendlyName"/> names.</summary>
    /// <param name="friendlyName">A certificate's friendly name.</param>
    /// <returns>The owners, or <see langword="null"/> when the name is not one <see cref="Write"/> made.</returns>
    public static IReadOnlyList<ServedIntermediateOwner>? ReadOwners(string friendlyName)
    {
        if (!friendlyName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var parts = friendlyName[Prefix.Length..].Split(' ');
        var owners = parts.Select(ReadOwner).OfType<ServedIntermediateOwner>().ToList();
        return owners.Count == parts.Length ? owners : null;
    }

    private static ServedIntermediateOwner? ReadOwner(string text) =>
        text.Split('/') is [var processId, var startTicks, var leasesId]
            && int.TryParse(processId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && long.TryParse(startTicks, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                ? new ServedIntermediateOwner(id, ticks, leasesId)
                : null;
}
