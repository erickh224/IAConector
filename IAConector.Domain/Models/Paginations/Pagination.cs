namespace IAConector.Domain.Models.Paginations;

public class Pagination<T> where T : class {
    public int Count { get; set; }
    public int PageIndex { get; set; }
    public int PageSize { get; set; }
    public int PageCount { get; set; }
    public T Data { get; set; } = null!;
}