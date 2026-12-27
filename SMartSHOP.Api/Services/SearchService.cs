using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using SMartSHOP.Api.DTOs;

namespace SMartSHOP.Api.Services;

public class SearchService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SearchService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SearchService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<SearchService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<SmartSearchQueryAnalysis?> AnalyzeQueryAsync(
        string query,
        IEnumerable<string> availableCategories,
        CancellationToken cancellationToken = default)
    {
        var normalizedInput = query.Trim();
        if (string.IsNullOrWhiteSpace(normalizedInput))
        {
            return null;
        }

        var categoryList = availableCategories
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var baseUrl = _configuration["Ollama:BaseUrl"] ?? "http://localhost:11434";
        var model = _configuration["Ollama:Model"] ?? "qwen2.5:3b";
        var timeoutSeconds = int.TryParse(_configuration["Ollama:TimeoutSeconds"], out var sec) ? sec : 8;
        var keepAlive = _configuration["Ollama:KeepAlive"] ?? "30m";

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var categoriesText = string.Join(", ", categoryList);
        var prompt =
            $"Popraw literówki w zapytaniu do sklepu: \"{normalizedInput}\". " +
            $"Dostępne kategorie: [{categoriesText}]. " +
            "Zasady:\n" +
            "1. correctedQuery to TYLKO poprawione zapytanie użytkownika (nigdy nie zamieniaj marki ani modelu na nazwę kategorii).\n" +
            "2. Jeśli użytkownik podał markę lub model, ustaw suggestedCategory na null i nie dodawaj ogólnych słów typu 'smartfon', 'telefon', 'laptop' do keywords.\n" +
            "3. keywords to maksymalnie 2-3 konkretne słowa z poprawionego zapytania.\n" +
            "Przykłady:\n" +
            "- \"smasung\" -> {\"correctedQuery\":\"Samsung\",\"keywords\":[\"Samsung\"],\"suggestedCategory\":null,\"maxPrice\":null}\n" +
            "- \"MakBook\" -> {\"correctedQuery\":\"MacBook\",\"keywords\":[\"MacBook\"],\"suggestedCategory\":null,\"maxPrice\":null}\n" +
            "- \"lapek do 4000\" -> {\"correctedQuery\":\"laptop\",\"keywords\":[\"laptop\"],\"suggestedCategory\":\"Laptopy\",\"maxPrice\":4000}\n" +
            "Zwróć WYŁĄCZNIE poprawny JSON.";

        var requestBody = new OllamaGenerateRequest
        {
            Model = model,
            Prompt = prompt,
            Stream = false,
            Format = "json",
            KeepAlive = keepAlive,
            Options = new OllamaOptions
            {
                Temperature = 0,
                NumPredict = 96,
                NumCtx = 1024
            }
        };

        try
        {
            var endpoint = $"{baseUrl.TrimEnd('/')}/api/generate";
            using var response = await _httpClient.PostAsJsonAsync(endpoint, requestBody, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Ollama zwróciła kod HTTP {StatusCode}.", response.StatusCode);
                return null;
            }

            var ollamaResponse = await response.Content.ReadFromJsonAsync<OllamaGenerateResponse>(
                JsonOptions,
                timeoutCts.Token);

            if (string.IsNullOrWhiteSpace(ollamaResponse?.Response))
            {
                return null;
            }

            var analysis = JsonSerializer.Deserialize<SmartSearchQueryAnalysis>(
                ollamaResponse.Response,
                JsonOptions);

            if (analysis is null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(analysis.CorrectedQuery))
            {
                analysis.CorrectedQuery = normalizedInput;
            }

            if (!string.IsNullOrWhiteSpace(analysis.SuggestedCategory) &&
                !categoryList.Contains(analysis.SuggestedCategory, StringComparer.OrdinalIgnoreCase))
            {
                analysis.SuggestedCategory = null;
            }

            _logger.LogDebug(
                "Ollama search: raw={Raw}, corrected={Corrected}, category={Category}",
                normalizedInput,
                analysis.CorrectedQuery,
                analysis.SuggestedCategory);

            return analysis;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Nie udało się przeanalizować zapytania przez Ollamę — użyto wyszukiwania SQL.");
            return null;
        }
    }

    private sealed class OllamaGenerateRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("prompt")]
        public string Prompt { get; set; } = string.Empty;

        [JsonPropertyName("stream")]
        public bool Stream { get; set; }

        [JsonPropertyName("format")]
        public string Format { get; set; } = "json";

        [JsonPropertyName("keep_alive")]
        public string? KeepAlive { get; set; }

        [JsonPropertyName("options")]
        public OllamaOptions? Options { get; set; }
    }

    private sealed class OllamaOptions
    {
        [JsonPropertyName("temperature")]
        public float Temperature { get; set; }

        [JsonPropertyName("num_predict")]
        public int NumPredict { get; set; }

        [JsonPropertyName("num_ctx")]
        public int NumCtx { get; set; }
    }

    private sealed class OllamaGenerateResponse
    {
        [JsonPropertyName("response")]
        public string Response { get; set; } = string.Empty;
    }
}