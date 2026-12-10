namespace DocFinder.Core.Models;

/// <summary>A folder to index, plus the groups allowed to see its contents.</summary>
public sealed class SourceConfig
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public List<string> AllowedGroups { get; set; } = new();
}

/// <summary>Any OpenAI-compatible endpoint (OpenAI, Azure OpenAI gateway, Ollama, vLLM, etc.).</summary>
public sealed class AiEndpointOptions
{
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
}

public sealed class ChunkingOptions
{
    public int MaxChars { get; set; } = 1200;
    public int Overlap { get; set; } = 200;
}

public sealed class SyncOptions
{
    public int IntervalMinutes { get; set; } = 15;
}

public sealed class DocFinderOptions
{
    public string IndexPath { get; set; } = "data/index.json";
    public string AdminGroup { get; set; } = "doc-admins";
    public AiEndpointOptions Embedding { get; set; } = new();
    public AiEndpointOptions Chat { get; set; } = new();
    public ChunkingOptions Chunking { get; set; } = new();
    public SyncOptions Sync { get; set; } = new();
    public List<SourceConfig> Sources { get; set; } = new();
}

/// <summary>One searchable slice of a document, with its embedding and access list.</summary>
public sealed class IndexedChunk
{
    public string Id { get; set; } = "";
    public string DocumentId { get; set; } = "";
    public string Title { get; set; } = "";
    public string FilePath { get; set; } = "";
    public int ChunkIndex { get; set; }
    public string Text { get; set; } = "";
    public string[] AllowedGroups { get; set; } = Array.Empty<string>();
    public DateTime LastModifiedUtc { get; set; }
    public float[] Embedding { get; set; } = Array.Empty<float>();
}

/// <summary>Sync manifest entry used to skip unchanged files.</summary>
public sealed class FileEntry
{
    public DateTime LastModifiedUtc { get; set; }
    public string[] AllowedGroups { get; set; } = Array.Empty<string>();
}

/// <summary>The identity used for every search. Built from SSO claims, never from client input.</summary>
public sealed record UserContext(string UserId, IReadOnlyCollection<string> Groups);

public sealed record SearchHit(
    string ChunkId,
    string Title,
    string FilePath,
    int ChunkIndex,
    string Text,
    DateTime LastModifiedUtc,
    double Score);

public sealed record Citation(int Number, string Title, string FilePath, DateTime LastModifiedUtc);

public sealed record Answer(bool Found, string Text, IReadOnlyList<Citation> Citations);
