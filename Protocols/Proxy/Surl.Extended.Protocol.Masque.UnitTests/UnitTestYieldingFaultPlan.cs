using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>An <see cref="IFaultPlan"/> that answers from another after a yield, as a <c>Surl.Api</c> hook that decides asynchronously does.</summary>
/// <param name="inner">The plan that decides.</param>
internal sealed class UnitTestYieldingFaultPlan(IFaultPlan inner) : IFaultPlan
{
    public async ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return await inner.FindAsync(point, cancellationToken);
    }
}
