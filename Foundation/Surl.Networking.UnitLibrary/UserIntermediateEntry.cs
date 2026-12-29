namespace Surl.Networking;

/// <summary>One certificate the user's intermediate store holds.</summary>
/// <param name="Thumbprint">Its SHA-1 thumbprint, as <see cref="System.Security.Cryptography.X509Certificates.X509Certificate2.Thumbprint"/> writes it.</param>
/// <param name="FriendlyName">Its friendly name; empty when it has none.</param>
internal sealed record UserIntermediateEntry(string Thumbprint, string FriendlyName);
