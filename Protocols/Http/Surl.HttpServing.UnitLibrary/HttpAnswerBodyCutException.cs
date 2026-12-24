namespace Surl.HttpServing;

/// <summary>
/// The response body stopped before its end: a fault rule's <see cref="HttpAnswerBodyCut"/> was made, or the file
/// being cut shrank. It is an <see cref="IOException"/>, so a writer treats it as a body that could not be sent whole.
/// </summary>
/// <param name="message">What stopped the body.</param>
public sealed class HttpAnswerBodyCutException(string message) : IOException(message);
