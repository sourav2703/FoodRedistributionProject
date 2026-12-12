namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>
/// Persistence-agnostic unit-of-work transaction. Implementations may be no-ops when the
/// configured provider (e.g. the EF Core InMemory provider used by unit tests) has no
/// transaction support.
/// </summary>
public interface ITransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);

    Task RollbackAsync(CancellationToken cancellationToken = default);
}
