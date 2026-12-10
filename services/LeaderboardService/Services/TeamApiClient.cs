using LeaderboardService.Models;
using System.Net.Http.Json;

namespace LeaderboardService.Services;

public class TeamApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public TeamApiClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<List<TeamDto>> GetTeamsAsync(
        CancellationToken cancellationToken = default)
    {
        var serviceUrl =
            _configuration["ServiceUrls:TeamManagementService"];

        if (string.IsNullOrWhiteSpace(serviceUrl))
        {
            throw new InvalidOperationException(
                "The Team Service URL is not configured.");
        }

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);

        // Get teams through their service instead of querying their tables.
        var teams = await client.GetFromJsonAsync<List<TeamDto>>(
            $"{serviceUrl.TrimEnd('/')}/api/teams",
            cancellationToken);

        return teams ?? throw new InvalidOperationException(
            "The Team Service returned an empty response.");
    }
}
