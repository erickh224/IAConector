using Ardalis.Specification;
using IAConector.Abstractions.Persistence.Specifications;

namespace IAConector.Abstractions.Persistence;

public interface IRepositoryAsync<T> : IRepositoryBase<T> where T : class {
    Task<(IEnumerable<T>, int)> ListAndCountAsync(GenericSpecificationPagined<T> specPaginated);
}

public interface IReadRepositoryAsync<T> : IReadRepositoryBase<T> where T : class {
}