namespace Surl.Composition.Stores;

/// <summary>
/// The command-line options the mail store is built with, read from the parsed command line by the caller so the stores
/// never reference <c>Surl.Cli</c> (ADR-0206, decision 8).
/// </summary>
/// <param name="AllowAnonymous">Whether anonymous mail access is allowed (<c>--allow-anonymous</c>).</param>
/// <param name="MaxUploadBytes">The largest message the store accepts, in bytes.</param>
/// <param name="DeliveredTo">Whether <c>--mail-delivered-to</c> is on.</param>
public sealed record MailStoreSettings(bool AllowAnonymous, long MaxUploadBytes, bool DeliveredTo);
