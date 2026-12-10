using LeaderboardService.Models;
using System.Net.Http.Json;

namespace LeaderboardService.Services;

public class PlayerApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public PlayerApiClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<List<PlayerDto>> GetPlayersAsync(
        CancellationToken cancellationToken = default)
    {
        var serviceUrl =
            _configuration["ServiceUrls:PlayerManagementService"];

        if (string.IsNullOrWhiteSpace(serviceUrl))
        {
            throw new InvalidOperationException(
                "The Player Service URL is not configured.");
        }

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);

        // Include the key required by the Player Service.
        var apiKey = _configuration["ServiceApiKeys:PlayerManagementService"];

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "The Player Service API key is not configured.");
        }

        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        // Request player data through the API.
        var players = await client.GetFromJsonAsync<List<PlayerDto>>(
            $"{serviceUrl.TrimEnd('/')}/api/players",
            cancellationToken);

        // An invalid response should not look like an empty player pool.
        return players ?? throw new InvalidOperationException(
            "The Player Service returned an empty response.");
    }
}