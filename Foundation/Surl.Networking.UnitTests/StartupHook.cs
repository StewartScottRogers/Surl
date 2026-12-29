/// <summary>
/// Lets a test run this assembly as a second process that serves a certificate chain until it is ended:
/// the test starts <c>dotnet exec</c> on the assembly with <c>DOTNET_STARTUP_HOOKS</c> naming it and
/// <see cref="Surl.Networking.ChainServingProcess.ChainDirectoryVariable"/> set. The runtime calls
/// <see cref="Initialize"/> before <c>Main</c>; without that variable it does nothing. The runtime requires
/// the name, and that the type has no namespace.
/// </summary>
internal static class StartupHook
{
    public static void Initialize()
    {
        var chainDirectory = Environment.GetEnvironmentVariable(Surl.Networking.ChainServingProcess.ChainDirectoryVariable);
        if (chainDirectory is not null)
        {
            Surl.Networking.ChainServingProcess.ServeUntilInputCloses(chainDirectory);
        }
    }
}
