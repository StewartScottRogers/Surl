using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>A test's own protocol server that holds the calendar store it found through <see cref="SurlProtocolServices.GetStore{T}"/>.</summary>
internal sealed class CalendarServer(CalendarStore store) : IConnectionProtocolServer
{
    public CalendarStore Store { get; } = store;

    public IReadOnlyList<string> Schemes { get; } = ["cal"];

    public Task ServeAsync(IConnection connection, ExchangeContext context) => Task.CompletedTask;
}
