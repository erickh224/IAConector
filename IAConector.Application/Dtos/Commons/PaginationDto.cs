namespace IAConector.Application.Dtos.Commons;

public class PaginationDto<T> where T : class {
    public int Count { get; set; }
    public int PageIndex { get; set; }
    public int PageSize { get; set; }
    public int PageCount { get; set; }
    public T Data { get; set; } = null!;

}

public class PaginationBaseQuery {
    public string? Filter { get; set; }

    private int _pageIndex = 1;
    public int PageIndex {
        get => _pageIndex;
        set => _pageIndex = (value <= 0) ? _pageIndex : value;
    }

    private int _maxPageSize = 1000;
    private int _pageSize = 100;
    public int PageSize {
        get => _pageSize;
        set => _pageSize = (value <= 0) ? 1 : (value > _maxPageSize) ? _maxPageSize : value;
    }
}