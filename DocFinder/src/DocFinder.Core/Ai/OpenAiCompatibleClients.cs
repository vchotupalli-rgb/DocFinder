namespace DocFinder.Core.Ai;

/// <summary>Calls POST {BaseUrl}/embeddings. Works with OpenAI, Azure gateways, and Ollama.</summary>
public sealed class OpenAiEmbeddingClient(HttpClient http, AiEndpointOptions options) : IEmbeddingProvider
{
    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/embeddings")
        {
            Content = JsonContent.Create(new { model = options.Model, input = texts })
        };
        AiHttp.ApplyAuth(request, options.ApiKey);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Empty embedding response.");

        return payload.Data.OrderBy(d => d.Index).Select(d => d.Embedding).ToList();
    }

    internal sealed record EmbeddingResponse(List<EmbeddingItem> Data);
    internal sealed record EmbeddingItem(int Index, float[] Embedding);
}

/// <summary>Calls POST {BaseUrl}/chat/completions with deterministic settings.</summary>
public sealed class OpenAiChatClient(HttpClient http, AiEndpointOptions options) : IChatClient
{
    public async Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/chat/completions")
        {
            Content = JsonContent.Create(new
            {
                model = options.Model,
                temperature = 0,
                messages = new object[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            })
        };
        AiHttp.ApplyAuth(request, options.ApiKey);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Empty chat response.");

        return payload.Choices.FirstOrDefault()?.Message.Content ?? string.Empty;
    }

    internal sealed record ChatResponse(List<ChatChoice> Choices);
    internal sealed record ChatChoice(ChatMessage Message);
    internal sealed record ChatMessage(string Role, string Content);
}

internal static class AiHttp
{
    public static void ApplyAuth(HttpRequestMessage request, string apiKey)
    {
        if (!string.IsNullOrEmpty(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
    }
}
