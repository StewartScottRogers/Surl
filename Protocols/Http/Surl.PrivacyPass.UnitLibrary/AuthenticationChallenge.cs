namespace Surl.PrivacyPass;

/// <summary>One scheme of an authentication field and its parameters in order, as <see cref="AuthenticationFieldParser" /> read them.</summary>
internal sealed class AuthenticationChallenge(string scheme)
{
    /// <summary>The scheme token, as written.</summary>
    public string Scheme { get; } = scheme;

    /// <summary>The <c>name=value</c> parameters, quotes removed.</summary>
    public List<(string Name, string Value)> Parameters { get; } = [];

    /// <summary>Finds the first parameter of a name, ignoring case.</summary>
    /// <param name="name">The parameter name.</param>
    /// <returns>The value, or null.</returns>
    public string? Find(string name)
    {
        foreach (var (parameterName, value) in Parameters)
        {
            if (string.Equals(parameterName, name, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }
}
