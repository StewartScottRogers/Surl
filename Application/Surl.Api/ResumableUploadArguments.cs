using System.Globalization;

namespace Surl.Api;

/// <summary>
/// Spells the resumable-upload members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own <c>--resumable-uploads</c> and
/// <c>--resumable-upload-lifetime</c> options (ADR-0221 decision 11, BL-2727) and refuses the combinations <c>surl</c> refuses, naming
/// the property.
/// </summary>
internal static class ResumableUploadArguments
{
    /// <summary>The most seconds an upload may lie untouched, as <c>--resumable-upload-lifetime</c> allows: seven days.</summary>
    public const int MaxLifetimeSeconds = 604800;

    /// <summary>Appends each resumable-upload option the options' members differ from the default for.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        if (options.ResumableUploads)
        {
            arguments.Add("--resumable-uploads");
        }

        if (options.ResumableUploadLifetimeSeconds is { } seconds)
        {
            arguments.AddRange(["--resumable-upload-lifetime", seconds.ToString(CultureInfo.InvariantCulture)]);
        }
    }

    /// <summary>Refuses resumable uploads without <see cref="SurlServerOptions.AllowUploads"/>, a lifetime without them, and a lifetime outside 1 to 604800.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">The members are misused.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        if (options.ResumableUploads && !options.AllowUploads)
        {
            throw new ArgumentException("ResumableUploads needs AllowUploads.", nameof(options));
        }

        if (options.ResumableUploadLifetimeSeconds is not { } seconds)
        {
            return;
        }

        if (!options.ResumableUploads)
        {
            throw new ArgumentException("ResumableUploadLifetimeSeconds needs ResumableUploads.", nameof(options));
        }

        if (seconds is < 1 or > MaxLifetimeSeconds)
        {
            throw new ArgumentException("ResumableUploadLifetimeSeconds must be from 1 to 604800.", nameof(options));
        }
    }
}
