using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// What every account store's <c>add_account</c> and <c>set_password</c> operations refuse, in the words
/// <c>Surl.Api</c>'s account members use, so <c>--seed</c>, the control endpoint, <c>Surl.Api</c> and surl-mcp
/// never create an account the command line's <c>-u</c> would refuse. An empty user name stays allowed: on
/// <c>accounts</c> it is the Bearer-token account.
/// </summary>
internal static class AccountOperationArguments
{
    /// <summary>Refuses a user name that holds <c>:</c>, which <c>-u</c> could not write.</summary>
    /// <param name="userName">The user name.</param>
    /// <exception cref="StoreOperationRefusedException">The name holds <c>:</c>.</exception>
    public static void RequireNoColonInUserName(string userName)
    {
        if (userName.Contains(':'))
        {
            throw new StoreOperationRefusedException("A user name may not hold ':'.");
        }
    }

    /// <summary>Refuses an empty password.</summary>
    /// <param name="password">The password.</param>
    /// <exception cref="StoreOperationRefusedException">The password is empty.</exception>
    public static void RequireNonEmptyPassword(string password)
    {
        if (password.Length == 0)
        {
            throw new StoreOperationRefusedException("A password may not be empty.");
        }
    }

    /// <summary>Refuses a new account's user name holding <c>:</c> and an empty password.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password.</param>
    public static void RequireValidNewAccount(string userName, string password)
    {
        RequireNoColonInUserName(userName);
        RequireNonEmptyPassword(password);
    }
}
