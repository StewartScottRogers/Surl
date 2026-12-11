using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The four operations every store that is an <see cref="AccountBook"/> describes as data (ADR-0200 decision 5,
/// ADR-0132, ADR-0170): <c>add_account</c>, <c>set_password</c>, <c>remove_account</c> and <c>list_accounts</c>. No
/// operation returns a password or anything derived from one; a list names the accounts only.
/// </summary>
internal static class AccountBookStoreOperations
{
    /// <summary>Builds the four operations over the store's own typed members.</summary>
    /// <param name="add">Adds an account; throws <see cref="ArgumentException"/> when the name is held.</param>
    /// <param name="setPassword">Gives an account a new password; returns whether an account had the name.</param>
    /// <param name="remove">Removes an account; returns whether an account had the name.</param>
    /// <param name="listUserNames">Lists the user names held.</param>
    /// <returns>The operations, in the order they are described.</returns>
    public static IReadOnlyList<StoreOperation> For(
        Action<Account> add,
        Func<string, string, bool> setPassword,
        Func<string, bool> remove,
        Func<IReadOnlyList<string>> listUserNames) =>
    [
        new StoreOperation(
            "add_account",
            StoreOperationKind.Seed,
            "Adds an account; a name already held is refused.",
            [
                UserName("The new account's user name."),
                Password("The account's password, never empty."),
                new StoreArgument("schemes", StoreArgumentType.Text, false, "The schemes it may log in on, comma-separated; every scheme when left out."),
            ],
            (values, writer, _) => Done(() =>
            {
                AccountOperationArguments.RequireValidNewAccount(values.Text("user_name")!, values.Text("password")!);
                Refusing(() => add(NewAccount(values)));
            })),
        new StoreOperation(
            "set_password",
            StoreOperationKind.Seed,
            "Gives an account a new password; writes whether an account had the name.",
            [UserName("The account's user name."), Password("The new password, never empty.")],
            (values, writer, _) => Done(() =>
            {
                AccountOperationArguments.RequireNonEmptyPassword(values.Text("password")!);
                writer.Flag("changed", Refusing(() => setPassword(values.Text("user_name")!, values.Text("password")!)));
            })),
        new StoreOperation(
            "remove_account",
            StoreOperationKind.Seed,
            "Removes an account; writes whether an account had the name.",
            [UserName("The account's user name.")],
            (values, writer, _) => Done(() => writer.Flag("removed", Refusing(() => remove(values.Text("user_name")!))))),
        new StoreOperation(
            "list_accounts",
            StoreOperationKind.List,
            "Lists the user names held, never a password.",
            [],
            (values, writer, _) => Done(() => WriteUserNames(writer, listUserNames()))),
    ];

    private static StoreArgument UserName(string description) =>
        new("user_name", StoreArgumentType.Text, true, description);

    private static StoreArgument Password(string description) =>
        new("password", StoreArgumentType.Text, true, description);

    private static Account NewAccount(StoreArgumentValues values)
    {
        var account = new Account(values.Text("user_name")!, values.Text("password")!);
        return values.Text("schemes") is { Length: > 0 } schemes
            ? account with { Schemes = schemes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal) }
            : account;
    }

    private static Task Done(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    // The book's own refusals are ArgumentExceptions; an operation reports them as the store's refusal.
    private static void Refusing(Action action) =>
        Refusing(() =>
        {
            action();
            return true;
        });

    private static bool Refusing(Func<bool> action)
    {
        try
        {
            return action();
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static void WriteUserNames(IStoreResultWriter writer, IReadOnlyList<string> userNames)
    {
        writer.BeginList("accounts");
        foreach (var userName in userNames)
        {
            writer.BeginItem();
            writer.Text("user_name", userName);
            writer.EndItem();
        }

        writer.EndList();
    }
}
