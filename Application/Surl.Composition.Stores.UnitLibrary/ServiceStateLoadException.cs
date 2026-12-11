namespace Surl.Composition.Stores;

/// <summary>
/// A store the start loads from the data directory could not be loaded; its message is the start's whole refusal
/// text after the <c>surl: </c> prefix, led by the exit code in parentheses: <c>(37) Could not read ...</c> for a
/// file, <c>(2) ...</c> for a mistake in the options such as a refused mail route.
/// </summary>
/// <param name="message">The refusal text.</param>
internal sealed class ServiceStateLoadException(string message) : Exception(message)
{
}
