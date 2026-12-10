using System.Net.Http.Json;
using LeaderboardService.Models;

namespace LeaderboardService.Services;

public class PerformanceApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public PerformanceApiClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<List<PlayerTotalDto>> GetTotalsAsync(
        IEnumerable<int> playerIds,
        CancellationToken cancellationToken = default)
    {
        var ids = playerIds.Distinct().ToArray();

        // No drafted players means there are no totals to request.
        if (ids.Length == 0)
        {
            return new List<PlayerTotalDto>();
        }

        var serviceUrl =
            _configuration["ServiceUrls:PerformanceService"];

        var apiKey =
            _configuration["ServiceApiKeys:PerformanceService"];

        if (string.IsNullOrWhiteSpace(serviceUrl))
        {
            throw new InvalidOperationException(
                "The Performance Service URL is not configured.");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "The Performance Service API key is not configured.");
        }

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        var results = new List<PlayerTotalDto>();

        // Keep requests small enough to avoid overly long URLs.
        foreach (var batch in ids.Chunk(100))
        {
            var query = string.Join(",", batch);
            var url =
                $"{serviceUrl.TrimEnd('/')}/api/stats/totals?playerIDs={query}";

            var totals =
                await client.GetFromJsonAsync<List<PlayerTotalDto>>(
                    url, cancellationToken);

            if (totals is null)
            {
                throw new InvalidOperationException(
                    "The Performance Service returned an empty response.");
            }

            results.AddRange(totals);
        }

        return results;
    }
}
