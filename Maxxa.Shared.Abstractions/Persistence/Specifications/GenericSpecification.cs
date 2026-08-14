using System.Linq.Expressions;
using Ardalis.Specification;

namespace Maxxa.Shared.Abstractions.Persistence.Specifications;

public class GenericSpecification<TModel> : Specification<TModel> where TModel : class {

    public GenericSpecification(Expression<Func<TModel, bool>>? where = null, bool ignoreQueryFilters = false, int limit = 100) {

        Query.IgnoreQueryFilters(ignoreQueryFilters);

        if(limit != 0) {
            Query.Take(limit);
        }
        if(where != null) {
            Query.Where(where).IgnoreQueryFilters(ignoreQueryFilters);
        }
    }

    public GenericSpecification<TModel> AddIncludes(params Expression<Func<TModel, object>>[] includes) {
        if(includes != null) {
            foreach(var include in includes) {
                Query.Include(include);
            }
        }
        return this;
    }

    public GenericSpecification<TModel> AddThenInclude(string thenInclude) {
        if(thenInclude != null) {
            Query.Include(thenInclude);
        }
        return this;
    }

    public GenericSpecification<TModel> AddOrderBy(Expression<Func<TModel, object?>> orderBy) {
        Query.OrderBy(orderBy);
        return this;
    }

    public GenericSpecification<TModel> AddOrderByDescending(Expression<Func<TModel, object?>> orderByDescending) {
        Query.OrderByDescending(orderByDescending);
        return this;
    }
}

public class GenericSpecificationPagined<TModel> : Specification<TModel> where TModel : class {
    public int TotalRecords { get; private set; }
    public int TotalPages { get; private set; }

    private int _pageIndex = 1;
    private bool _ignoreQueryFilters;
    private Expression<Func<TModel, bool>>? _filterExpression;

    private int PageIndex {
        get => _pageIndex;
        set => _pageIndex = (value <= 0) ? _pageIndex : value;
    }

    private int _maxPageSize = 100;
    private int _pageSize = 10;
    private int PageSize {
        get => _pageSize;
        set => _pageSize = (value > _maxPageSize) ? _maxPageSize : value;
    }

    private bool _isPagingEnable;

    public GenericSpecificationPagined(
        int valPageIndex = 0, int pageSize = 100,
        Expression<Func<TModel, bool>>? where = null,
        bool ignoreQueryFilters = false,
        bool valIsPagingEnable = true

        ) {
        _ignoreQueryFilters = ignoreQueryFilters;
        _filterExpression = where;
        _isPagingEnable = valIsPagingEnable;
        PageIndex = valPageIndex;
        PageSize = pageSize;
        Query.IgnoreQueryFilters(ignoreQueryFilters);

        if(where != null) {
            Query.Where(where);
        }

        if(_isPagingEnable) {
            Query.Skip(pageSize * (PageIndex - 1)).Take(PageSize);
        }
    }

    public GenericSpecificationPagined() : this(0, 100, null, false, true) {

    }

    public GenericSpecificationPagined<TModel> AddIncludes(params Expression<Func<TModel, object>>[] includes) {
        if(includes != null) {
            if(includes != null) {
                foreach(var include in includes) {
                    Query.Include(include);
                }
            }
        }
        return this;
    }

    public GenericSpecificationPagined<TModel> AddOrderBy(Expression<Func<TModel, object?>> orderBy) {
        Query.OrderBy(orderBy);
        return this;
    }

    public GenericSpecificationPagined<TModel> AddOrderByDescending(Expression<Func<TModel, object?>> orderByDescending) {
        Query.OrderByDescending(orderByDescending);
        return this;
    }

    public GenericSpecificationPagined<TModel> AddOrderByThenByDescending(Expression<Func<TModel, object?>> orderByDescending, Expression<Func<TModel, object?>> thenByDescending) {
        Query.OrderBy(orderByDescending).ThenByDescending(thenByDescending);
        return this;
    }

    public void SetTotalRecords(int totalRecords) {
        TotalRecords = totalRecords;
        CalculateTotalPages();
    }

    private void CalculateTotalPages() {
        TotalPages = Convert.ToInt32(Math.Ceiling(Convert.ToDecimal(TotalRecords) / PageSize));
    }

    public Expression<Func<TModel, bool>>? GetFilterExpression() {
        return _filterExpression;
    }

    public bool GetIgnoreQueryFilters() {
        return _ignoreQueryFilters;
    }
}
