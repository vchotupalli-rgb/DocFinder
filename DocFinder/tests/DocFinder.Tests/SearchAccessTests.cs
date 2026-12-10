using DocFinder.Core.Abstractions;
using DocFinder.Core.Models;
using DocFinder.Core.Search;
using DocFinder.Core.Storage;
using Xunit;

namespace DocFinder.Tests;

public class SearchAccessTests
{
    private sealed class FakeEmbedder : IEmbeddingProvider
    {
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
        {
            IReadOnlyList<float[]> vectors = texts.Select(_ => new float[] { 1f, 0f }).ToList();
            return Task.FromResult(vectors);
        }
    }

    [Fact]
    public async Task RestrictedChunks_AreInvisibleToUsersWithoutTheGroup()
    {
        var store = ChunkStore.Open(Path.Combine(Path.GetTempPath(), $"idx-{Guid.NewGuid()}.json"));
        store.Replace(
            "hr.pdf",
            new FileEntry { LastModifiedUtc = DateTime.UtcNow, AllowedGroups = new[] { "hr" } },
            new List<IndexedChunk>
            {
                new()
                {
                    Id = "d1:0",
                    DocumentId = "d1",
                    Title = "Leave Policy",
                    FilePath = "hr.pdf",
                    ChunkIndex = 0,
                    Text = "Parental leave is sixteen weeks for eligible staff.",
                    AllowedGroups = new[] { "hr" },
                    LastModifiedUtc = DateTime.UtcNow,
                    Embedding = new float[] { 1f, 0f }
                }
            });

        var searcher = new HybridSearcher(store, new FakeEmbedder());

        var denied = await searcher.SearchAsync("parental leave", new UserContext("bob", new[] { "all-staff" }));
        Assert.Empty(denied);

        var allowed = await searcher.SearchAsync("parental leave", new UserContext("ann", new[] { "hr" }));
        Assert.Single(allowed);
    }

    [Fact]
    public async Task ChunksWithNoGroups_AreDeniedByDefault()
    {
        var store = ChunkStore.Open(Path.Combine(Path.GetTempPath(), $"idx-{Guid.NewGuid()}.json"));
        store.Replace(
            "orphan.docx",
            new FileEntry { LastModifiedUtc = DateTime.UtcNow, AllowedGroups = Array.Empty<string>() },
            new List<IndexedChunk>
            {
                new()
                {
                    Id = "o1:0",
                    DocumentId = "o1",
                    Title = "Orphan",
                    FilePath = "orphan.docx",
                    Text = "Some text",
                    AllowedGroups = Array.Empty<string>(),
                    LastModifiedUtc = DateTime.UtcNow,
                    Embedding = new float[] { 1f, 0f }
                }
            });

        var searcher = new HybridSearcher(store, new FakeEmbedder());
        var hits = await searcher.SearchAsync("text", new UserContext("admin", new[] { "everyone" }));

        Assert.Empty(hits);
    }
}
