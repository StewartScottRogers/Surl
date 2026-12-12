namespace Surl.ObliviousHttp;

/// <summary>What reading a Binary HTTP message gave: the message, or the named reason it is invalid.</summary>
/// <typeparam name="TMessage">The message type.</typeparam>
/// <param name="Message">The message, or <see langword="null"/> when it is malformed.</param>
/// <param name="Malformation">Why it is malformed, or <see cref="BinaryHttpMalformation.None"/>.</param>
public sealed record BinaryHttpDecoding<TMessage>(TMessage? Message, BinaryHttpMalformation Malformation)
    where TMessage : class
{
    /// <summary>Whether <see cref="Message"/> is there.</summary>
    public bool IsWellFormed => Malformation == BinaryHttpMalformation.None;
}
