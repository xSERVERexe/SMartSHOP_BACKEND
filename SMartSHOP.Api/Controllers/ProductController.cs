using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SMartSHOP.Api.Data;
using SMartSHOP.Api.DTOs;
using SMartSHOP.Api.Models;
using SMartSHOP.Api.Services;

namespace SMartSHOP.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly SearchService _SearchService;

    public ProductsController(AppDbContext context, SearchService SearchService)
    {
        _context = context;
        _SearchService = SearchService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProductDto>>> GetProducts()
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Select(p => new ProductDto
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                Price = p.Price,
                StockQuantity = p.StockQuantity,
                CategoryName = p.Category != null ? p.Category.Name : "Brak kategorii"
            })
            .ToListAsync();

        return Ok(products);
    }

    [HttpGet("paged")]
    public async Task<ActionResult<PagedResultDto<ProductDto>>> GetPagedProducts(
        [FromQuery] int limit = 20,
        [FromQuery] int offset = 0,
        [FromQuery] string? q = null,
        [FromQuery] string? category = null,
        CancellationToken cancellationToken = default)
    {
        if (limit < 1)
        {
            return BadRequest(new { message = "Parametr 'limit' musi być większy lub równy 1." });
        }

        if (offset < 0)
        {
            return BadRequest(new { message = "Parametr 'offset' musi być większy lub równy 0." });
        }

        var normalizedLimit = Math.Min(limit, 100);

        var query = _context.Products
            .Include(p => p.Category)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(category) &&
            !string.Equals(category.Trim(), "ALL", StringComparison.OrdinalIgnoreCase))
        {
            var trimmedCategory = category.Trim();
            query = query.Where(p =>
                p.Category != null &&
                EF.Functions.ILike(p.Category.Name, trimmedCategory));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var trimmedQ = q.Trim();
            query = query.Where(p =>
                EF.Functions.ILike(p.Name, $"%{trimmedQ}%") ||
                EF.Functions.ILike(p.Description, $"%{trimmedQ}%") ||
                (p.Category != null && EF.Functions.ILike(p.Category.Name, $"%{trimmedQ}%")));
        }

        var orderedQuery = query
            .OrderBy(p => p.Id)
            .Select(p => new ProductDto
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                Price = p.Price,
                StockQuantity = p.StockQuantity,
                CategoryName = p.Category != null ? p.Category.Name : "Brak kategorii"
            });

        var total = await orderedQuery.CountAsync(cancellationToken);

        var items = await orderedQuery
            .Skip(offset)
            .Take(normalizedLimit)
            .ToListAsync(cancellationToken);

        return Ok(new PagedResultDto<ProductDto>
        {
            Total = total,
            Count = items.Count,
            Offset = offset,
            Limit = normalizedLimit,
            Items = items
        });
    }

    [HttpGet("search")]
    public async Task<ActionResult<ProductSearchResponseDto>> SearchProducts(
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        var rawQuery = (q ?? string.Empty).Trim();
        var allProducts = await _context.Products
            .Include(p => p.Category)
            .ToListAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(rawQuery))
        {
            return Ok(new ProductSearchResponseDto
            {
                OriginalQuery = string.Empty,
                CorrectedQuery = null,
                UsedAi = false,
                Items = allProducts.Select(MapToDto).ToList()
            });
        }

        var categoryNames = await _context.Categories
            .Select(c => c.Name)
            .ToListAsync(cancellationToken);

        var aiAnalysis = await _SearchService.AnalyzeQueryAsync(
            rawQuery,
            categoryNames,
            cancellationToken);

        var terms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddTokens(terms, rawQuery);

        string? correctedQuery = null;
        string? suggestedCategory = null;
        decimal? maxPrice = null;

        if (aiAnalysis != null)
        {
            if (!string.IsNullOrWhiteSpace(aiAnalysis.CorrectedQuery))
            {
                correctedQuery = aiAnalysis.CorrectedQuery.Trim();
                AddTokens(terms, correctedQuery);
            }

            foreach (var keyword in aiAnalysis.Keywords)
            {
                AddTokens(terms, keyword);
            }

            if (!string.IsNullOrWhiteSpace(aiAnalysis.SuggestedCategory))
            {
                suggestedCategory = aiAnalysis.SuggestedCategory.Trim();
            }

            if (aiAnalysis.MaxPrice is > 0)
            {
                maxPrice = aiAnalysis.MaxPrice;
            }
        }

        var scored = allProducts
            .Select(product => new
            {
                Product = product,
                Score = ScoreProduct(product, rawQuery, correctedQuery, terms, suggestedCategory, maxPrice)
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Product.Name)
            .Select(x => MapToDto(x.Product))
            .ToList();

        return Ok(new ProductSearchResponseDto
        {
            OriginalQuery = rawQuery,
            CorrectedQuery = !string.Equals(correctedQuery, rawQuery, StringComparison.OrdinalIgnoreCase)
                ? correctedQuery
                : null,
            UsedAi = aiAnalysis != null,
            Items = scored
        });
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ProductDto>> GetProduct(int id)
    {
        var product = await _context.Products
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null)
        {
            return NotFound(new { message = $"Produkt o ID {id} nie istnieje." });
        }

        return Ok(MapToDto(product));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<ProductDto>> CreateProduct(CreateProductDto dto)
    {
        var category = await _context.Categories.FindAsync(dto.CategoryId);
        if (category == null)
        {
            return BadRequest(new { message = $"Kategoria o ID {dto.CategoryId} nie istnieje." });
        }

        var product = new Product
        {
            Name = dto.Name,
            Description = dto.Description,
            Price = dto.Price,
            StockQuantity = dto.StockQuantity,
            CategoryId = dto.CategoryId
        };

        _context.Products.Add(product);
        await _context.SaveChangesAsync();

        var resultDto = new ProductDto
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            StockQuantity = product.StockQuantity,
            CategoryName = category.Name
        };

        return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, resultDto);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id}")]
    public async Task<ActionResult<ProductDto>> UpdateProduct(int id, CreateProductDto dto)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
        {
            return NotFound(new { message = $"Produkt o ID {id} nie istnieje." });
        }

        var category = await _context.Categories.FindAsync(dto.CategoryId);
        if (category == null)
        {
            return BadRequest(new { message = $"Kategoria o ID {dto.CategoryId} nie istnieje." });
        }

        product.Name = dto.Name;
        product.Description = dto.Description;
        product.Price = dto.Price;
        product.StockQuantity = dto.StockQuantity;
        product.CategoryId = dto.CategoryId;

        await _context.SaveChangesAsync();

        var resultDto = new ProductDto
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            StockQuantity = product.StockQuantity,
            CategoryName = category.Name
        };

        return Ok(resultDto);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
        {
            return NotFound(new { message = $"Produkt o ID {id} nie istnieje." });
        }

        _context.Products.Remove(product);
        await _context.SaveChangesAsync();

        return NoContent();
    }

    private static ProductDto MapToDto(Product p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        Description = p.Description,
        Price = p.Price,
        StockQuantity = p.StockQuantity,
        CategoryName = p.Category != null ? p.Category.Name : "Brak kategorii"
    };

    private static void AddTokens(HashSet<string> target, string text)
    {
        var parts = text.Split(
            new[] { ' ', ',', '.', ';', ':', '-', '_', '/', '\\', '(', ')', '!', '?' },
            StringSplitOptions.RemoveEmptyEntries);

        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (trimmed.Length >= 2)
            {
                target.Add(trimmed);
            }
        }
    }

    private static int ScoreProduct(
        Product product,
        string rawQuery,
        string? correctedQuery,
        HashSet<string> terms,
        string? suggestedCategory,
        decimal? maxPrice)
    {
        if (maxPrice.HasValue && product.Price > maxPrice.Value)
        {
            return 0;
        }

        var name = product.Name ?? string.Empty;
        var description = product.Description ?? string.Empty;
        var categoryName = product.Category?.Name ?? string.Empty;

        var score = 0;

        if (name.Contains(rawQuery, StringComparison.OrdinalIgnoreCase))
        {
            score += 20;
        }

        if (!string.IsNullOrWhiteSpace(correctedQuery) &&
            name.Contains(correctedQuery, StringComparison.OrdinalIgnoreCase))
        {
            score += 16;
        }

        if (!string.IsNullOrWhiteSpace(suggestedCategory) &&
            categoryName.Contains(suggestedCategory, StringComparison.OrdinalIgnoreCase))
        {
            score += 10;
        }

        foreach (var term in terms)
        {
            if (name.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                score += 6;
            }
            else if (categoryName.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                score += 4;
            }
            else if (description.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                score += 2;
            }
        }

        return score;
    }
}