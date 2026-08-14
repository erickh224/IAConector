using Ardalis.Specification;
using Maxxa.Shared.Abstractions.Persistence.Specifications;

namespace Maxxa.Shared.Abstractions.Persistence;

public interface IRepositoryAsync<T> : IRepositoryBase<T> where T : class {
    Task<(IEnumerable<T>, int)> ListAndCountAsync(GenericSpecificationPagined<T> specPaginated);
}

public interface IReadRepositoryAsync<T> : IReadRepositoryBase<T> where T : class {
}