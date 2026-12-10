using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>A test's own line protocol server for scheme <c>cal</c>: the line <c>LIST</c> is answered with one line for each event of the calendar store and a final <c>END</c> line, then the connection ends.</summary>
internal sealed class CalendarProtocolServer(CalendarStore store) : IConnectionProtocolServer
{
    public IReadOnlyList<string> Schemes { get; } = ["cal"];

    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        var command = await ReadLineAsync(connection, context.CancellationToken);
        var answer = command == "LIST"
            ? string.Concat(store.Titles.Select(title => title + "\r\n")) + "END\r\n"
            : "ERR unknown command\r\n";
        await connection.WriteAsync(Encoding.UTF8.GetBytes(answer), context.CancellationToken);
        await connection.CompleteWritesAsync(context.CancellationToken);
    }

    private static async Task<string> ReadLineAsync(IConnection connection, CancellationToken cancellationToken)
    {
        var line = new StringBuilder();
        var one = new byte[1];
        while (await connection.ReadAsync(one, cancellationToken) > 0 && one[0] != (byte)'\n')
        {
            line.Append((char)one[0]);
        }

        return line.ToString().TrimEnd('\r');
    }
}
