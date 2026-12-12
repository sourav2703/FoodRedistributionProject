using FoodRedistribution.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace FoodRedistribution.Infrastructure.Persistence;

/// <summary>Wraps an EF Core relational transaction.</summary>
internal sealed class EfTransactionScope : ITransactionScope
{
    private readonly IDbContextTransaction _transaction;
    private bool _completed;

    public EfTransactionScope(IDbContextTransaction transaction)
    {
        _transaction = transaction;
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        await _transaction.CommitAsync(cancellationToken);
        _completed = true;
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        if (_completed)
        {
            return;
        }

        await _transaction.RollbackAsync(cancellationToken);
    }

    public ValueTask DisposeAsync() => _transaction.DisposeAsync();
}

/// <summary>
/// Used by providers without transaction support (the InMemory provider in unit tests).
/// </summary>
internal sealed class NoOpTransactionScope : ITransactionScope
{
    public static readonly NoOpTransactionScope Instance = new();

    private NoOpTransactionScope()
    {
    }

    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
