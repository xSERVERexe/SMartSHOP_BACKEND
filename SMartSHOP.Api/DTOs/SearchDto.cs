namespace SMartSHOP.Api.DTOs;

public class SmartSearchQueryAnalysis
{
    public string CorrectedQuery { get; set; } = string.Empty;
    public List<string> Keywords { get; set; } = new();
    public string? SuggestedCategory { get; set; }
    public decimal? MaxPrice { get; set; }
}

public class ProductSearchResponseDto
{
    public string OriginalQuery { get; set; } = string.Empty;
    public string? CorrectedQuery { get; set; }
    public bool UsedAi { get; set; }
    public List<ProductDto> Items { get; set; } = new();
}