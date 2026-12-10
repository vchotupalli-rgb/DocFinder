using System.Text.Json;
using DocFinder.Api.Services;
using DocFinder.Core.Abstractions;
using DocFinder.Core.Ai;
using DocFinder.Core.Answers;
using DocFinder.Core.Ingestion;
using DocFinder.Core.Models;
using DocFinder.Core.Search;
using DocFinder.Core.Storage;

var builder = WebApplication.CreateBuilder(args);

var options = builder.Configuration.GetSection("DocFinder").Get<DocFinderOptions>() ?? new DocFinderOptions();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(options.Chunking);
builder.Services.AddHttpClient();

builder.Services.AddSingleton<ChunkStore>(_ => ChunkStore.Open(options.IndexPath));
builder.Services.AddSingleton<IEmbeddingProvider>(sp =>
    new OpenAiEmbeddingClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(), options.Embedding));
builder.Services.AddSingleton<IChatClient>(sp =>
    new OpenAiChatClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(), options.Chat));
builder.Services.AddSingleton<HybridSearcher>();
builder.Services.AddSingleton<AnswerService>();
builder.Services.AddSingleton<IngestionService>();
builder.Services.AddHostedService<SyncWorker>();

// PRODUCTION: add your SSO here, for example:
//   builder.Services.AddAuthentication(...).AddNegotiate(); // or AddOpenIdConnect / AddJwtBearer
//   app.UseAuthentication();
// Configure the identity provider so the principal carries one "groups" claim per group.

var app = builder.Build();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/api/search", async (
    SearchRequest req,
    HttpContext http,
    IWebHostEnvironment env,
    HybridSearcher searcher,
    CancellationToken ct) =>
{
    var user = UserResolver.Resolve(http, env);
    if (user is null) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(req.Query)) return Results.BadRequest(new { error = "Query is required." });

    var hits = await searcher.SearchAsync(req.Query, user, Math.Clamp(req.TopK ?? 8, 1, 25), ct);
    return Results.Ok(hits);
});

app.MapPost("/api/ask", async (
    AskRequest req,
    HttpContext http,
    IWebHostEnvironment env,
    AnswerService answers,
    CancellationToken ct) =>
{
    var user = UserResolver.Resolve(http, env);
    if (user is null) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(req.Question)) return Results.BadRequest(new { error = "Question is required." });

    var answer = await answers.AskAsync(req.Question, user, ct);
    return Results.Ok(answer);
});

app.MapPost("/api/feedback", async (
    FeedbackRequest req,
    HttpContext http,
    IWebHostEnvironment env) =>
{
    var user = UserResolver.Resolve(http, env);
    if (user is null) return Results.Unauthorized();

    Directory.CreateDirectory("data");
    var line = JsonSerializer.Serialize(new
    {
        ts = DateTime.UtcNow,
        user = user.UserId,
        req.Question,
        req.Helpful,
        req.Comment
    });
    await File.AppendAllTextAsync("data/feedback.jsonl", line + Environment.NewLine);
    return Results.Accepted();
});

app.MapPost("/api/admin/sync", async (
    HttpContext http,
    IWebHostEnvironment env,
    IngestionService ingestion,
    CancellationToken ct) =>
{
    var user = UserResolver.Resolve(http, env);
    if (user is null) return Results.Unauthorized();
    if (!user.Groups.Contains(options.AdminGroup, StringComparer.OrdinalIgnoreCase)) return Results.Forbid();

    await ingestion.SyncAsync(options.Sources, ct);
    return Results.Ok(new { status = "sync complete" });
});

app.Run();

public sealed record SearchRequest(string Query, int? TopK);
public sealed record AskRequest(string Question);
public sealed record FeedbackRequest(string Question, bool Helpful, string? Comment);
