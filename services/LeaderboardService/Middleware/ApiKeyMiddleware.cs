namespace LeaderboardService.Middleware;

public class ApiKeyMiddleware
{
    private readonly RequestDelegate _next;

    public ApiKeyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        IConfiguration configuration)
    {
        // Protect all API routes.
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await _next(context);
            return;
        }

        var expectedKey = configuration["ApiKey"];

        if (string.IsNullOrWhiteSpace(expectedKey))
        {
            context.Response.StatusCode = 503;
            await context.Response.WriteAsJsonAsync(
                new { message = "API authentication is not configured." });
            return;
        }

        var suppliedKey = context.Request.Headers["X-Api-Key"].ToString();

        if (!string.Equals(expectedKey, suppliedKey, StringComparison.Ordinal))
        {
            context.Response.StatusCode = 401;
            await context.Response.WriteAsJsonAsync(
                new { message = "Missing or invalid API key." });
            return;
        }

        await _next(context);
    }
}
