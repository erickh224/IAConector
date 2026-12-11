
using Ardalis.Specification.EntityFrameworkCore;
using IAConector.Abstractions.Persistence;
using IAConector.Abstractions.Persistence.Specifications;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

public class RepositoryAsync<T> : RepositoryBase<T>, IRepositoryAsync<T> where T : class {

    private readonly IAConectorDbContext _dbContext;

    public RepositoryAsync(IAConectorDbContext valDbContext) : base(valDbContext) {
        _dbContext = valDbContext;
    }

    public override Task<int> DeleteAsync(T entity, CancellationToken cancellationToken = default) {
        var entry = _dbContext.Entry(entity);
        var isDeletedProperty = entry.Metadata.FindProperty("IsDeleted");
        if(isDeletedProperty?.PropertyInfo?.PropertyType == typeof(bool)) {
            entry.Property("IsDeleted").CurrentValue = true;
            entry.State = EntityState.Modified;
        }
        else {
            _dbContext.Set<T>().Remove(entity);
        }
        return Task.FromResult(1);
    }

    public override Task<int> DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) {
        var entityList = entities.ToList();
        foreach(var entity in entityList) {
            var entry = _dbContext.Entry(entity);
            var isDeletedProperty = entry.Metadata.FindProperty("IsDeleted");
            if(isDeletedProperty?.PropertyInfo?.PropertyType == typeof(bool)) {
                entry.Property("IsDeleted").CurrentValue = true;
                entry.State = EntityState.Modified;
            }
            else {
                _dbContext.Set<T>().Remove(entity);
            }
        }
        return Task.FromResult(entityList.Count);
    }

    public override Task<int> UpdateAsync(T entity, CancellationToken cancellationToken = default) {
        _dbContext.Set<T>().Update(entity);
        return Task.FromResult(1);
    }

    public override Task<int> UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) {
        var entityList = entities.ToList();
        _dbContext.Set<T>().UpdateRange(entityList);
        return Task.FromResult(entityList.Count);
    }

    public async Task<(IEnumerable<T>, int)> ListAndCountAsync(GenericSpecificationPagined<T> specPaginated) {
        var data = await ListAsync(specPaginated);
        var countSpec = CreateCountSpecification(specPaginated);
        var totalRecords = await CountAsync(countSpec);
        return (data, totalRecords);
    }

    private GenericSpecification<T> CreateCountSpecification(GenericSpecificationPagined<T> specPaginated) {
        var filter = specPaginated.GetFilterExpression();
        var countSpec = new GenericSpecification<T>(filter, ignoreQueryFilters: specPaginated.GetIgnoreQueryFilters());
        return countSpec;
    }
}