namespace Maxxa.Shared.Abstractions.Persistence;

public interface IUnitOfWork : IDisposable {
    void Detached<T>(T vRecord) where T : class;
    IRepositoryAsync<TEntity> Repository<TEntity>() where TEntity : class;
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<Task<TResult>> operation, CancellationToken cancellationToken = default);
    Task ExecuteInTransactionAsync(Func<Task> operation, CancellationToken cancellationToken = default);
    Task<TResult> ExecuteInTransactionWithStrategyAsync<TResult>(Func<Task<TResult>> operation, CancellationToken cancellationToken = default);
    Task ExecuteInTransactionWithStrategyAsync(Func<Task> operation, CancellationToken cancellationToken = default);
}