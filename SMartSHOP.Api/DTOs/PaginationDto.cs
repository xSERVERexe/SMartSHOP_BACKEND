namespace SMartSHOP.Api.DTOs;

public class PagedResultDto<T>
{
    public int Total { get; set; }
    public int Count { get; set; }
    public int Offset { get; set; }
    public int Limit { get; set; }
    public List<T> Items { get; set; } = new();
}