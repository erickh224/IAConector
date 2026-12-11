using System.Collections;
using IAConector.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IAConector.Infra.EntityFramework.UnitOfWorks;

public class UnitOfWork : IUnitOfWork {

    private readonly Hashtable _repositories = new();
    private readonly IAConectorDbContext _context;
    private IDbContextTransaction? _currentTransaction;

    public UnitOfWork(IAConectorDbContext valContext) {
        _context = valContext;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) {
        if(_currentTransaction != null) {
            return await SaveChangesWithoutStrategyAsync(cancellationToken);
        }
        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () => {
            return await _context.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<TResult> ExecuteInTransactionWithStrategyAsync<TResult>(Func<Task<TResult>> operation, CancellationToken cancellationToken = default) {
        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () => {
            await BeginTransactionAsync(cancellationToken);
            try {
                var result = await operation();
                await SaveChangesWithoutStrategyAsync(cancellationToken);
                await CommitTransactionAsync(cancellationToken);
                return result;
            } catch {
                await RollbackTransactionAsync(cancellationToken);
                throw;
            }
        });
    }

    public async Task ExecuteInTransactionWithStrategyAsync(Func<Task> operation, CancellationToken cancellationToken = default) {
        await ExecuteInTransactionWithStrategyAsync(async () => {
            await operation();
            return true;
        }, cancellationToken);
    }

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default) {
        if(_currentTransaction != null) {
            return;
        }
        _currentTransaction = await _context.Database.BeginTransactionAsync(cancellationToken);
    }

    private async Task<int> SaveChangesWithoutStrategyAsync(CancellationToken cancellationToken = default) {
        return await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default) {
        if(_currentTransaction != null) {
            await _currentTransaction.CommitAsync(cancellationToken);
            await _currentTransaction.DisposeAsync();
            _currentTransaction = null;
        }
    }

    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default) {
        if(_currentTransaction != null) {
            await _currentTransaction.RollbackAsync(cancellationToken);
            await _currentTransaction.DisposeAsync();
            _currentTransaction = null;
        }
    }

    public void Detached<T>(T vRecord) where T : class {
        if(vRecord is null) return;
        var entry = _context.Entry(vRecord);
        if(entry.State != EntityState.Detached) {
            entry.State = EntityState.Detached;
        }
    }

    public void Dispose() {
        _currentTransaction?.Dispose();
    }

    public IRepositoryAsync<TEntity> Repository<TEntity>() where TEntity : class {
        var vType = typeof(TEntity).Name;
        if(!_repositories.ContainsKey(vType)) {
            var vRespositoryType = typeof(Repositories.RepositoryAsync<>);
            var vRespositoryInstance = Activator.CreateInstance(vRespositoryType.MakeGenericType(typeof(TEntity)), _context);
            _repositories.Add(vType, vRespositoryInstance);
        }
        return (IRepositoryAsync<TEntity>)_repositories[vType]!;
    }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<Task<TResult>> operation, CancellationToken cancellationToken = default) {
        await BeginTransactionAsync(cancellationToken);
        try {
            var result = await operation();
            await SaveChangesWithoutStrategyAsync(cancellationToken);
            await CommitTransactionAsync(cancellationToken);
            return result;
        } catch {
            await RollbackTransactionAsync(cancellationToken);
            throw;
        }
    }

    public async Task ExecuteInTransactionAsync(Func<Task> operation, CancellationToken cancellationToken = default) {
        await ExecuteInTransactionAsync(async () => {
            await operation();
            return true;
        }, cancellationToken);
    }
}