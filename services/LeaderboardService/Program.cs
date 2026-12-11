using LeaderboardService.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddHttpClient();
builder.Services.AddScoped<LeaderboardService.Services.RankingService>();
builder.Services.AddScoped<LeaderboardService.Services.PlayerApiClient>();
builder.Services.AddScoped<LeaderboardService.Services.TeamApiClient>();

// Read the database connection from User Secrets or Azure settings.
builder.Services.AddDbContext<LeaderboardDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("FantasySportsDb")));
builder.Services.AddScoped<LeaderboardService.Services.LeaderboardStorageService>();
builder.Services.AddScoped<LeaderboardService.Services.PerformanceApiClient>();
builder.Services.AddScoped<LeaderboardService.Services.LeaderboardRefreshService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins("http://localhost:5500")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseRouting();
app.UseCors("Frontend");

app.UseMiddleware<LeaderboardService.Middleware.ApiKeyMiddleware>();

app.UseAuthorization();

app.MapControllers();

app.Run();
