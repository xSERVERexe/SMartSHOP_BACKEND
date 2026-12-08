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
        var baseUrl = _configuration["Ollama:BaseUrl"] ?? "http://localhost:11434";
        var model = _configuration["Ollama:Model"] ?? "gemma2:2b";
        var timeoutSeconds = int.TryParse(_configuration["Ollama:TimeoutSeconds"], out var sec) ? sec : 8;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var categoriesText = string.Join(", ", availableCategories);
        var prompt =
            $"Jesteś asystentem wyszukiwarki sklepu elektronicznego. Użytkownik wpisał: \"{query}\". " +
            $"Dostępne kategorie w sklepie: [{categoriesText}]. " +
            "Popraw literówki, rozwiń potoczne nazwy (np. 'lapek' -> 'laptop', 'sluchwaki' -> 'słuchawki', 'fon'/'smarfon' -> 'smartfon') " +
            "i zwróć WYŁĄCZNIE poprawny obiekt JSON o polach: " +
            "{\"correctedQuery\": string, \"keywords\": string[], \"suggestedCategory\": string|null, \"maxPrice\": number|null}. " +
            "W keywords podaj 2-5 krótkich polskich słów kluczowych w mianowniku lub rdzeniach słów, bez zbędnych znaków. " +
            "Jeśli żądanie nie dotyczy żadnej z dostępnych kategorii, ustaw suggestedCategory na null.";

        var requestBody = new OllamaGenerateRequest
        {
            Model = model,
            Prompt = prompt,
            Stream = false,
            Format = "json"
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
    }

    private sealed class OllamaGenerateResponse
    {
        [JsonPropertyName("response")]
        public string Response { get; set; } = string.Empty;
    }
}