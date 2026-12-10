namespace DocFinder.Core.Search;

/// <summary>
/// Hybrid retrieval: semantic (cosine over embeddings) + keyword (BM25),
/// merged with Reciprocal Rank Fusion. Access control is applied before ranking.
/// </summary>
public sealed class HybridSearcher(ChunkStore store, IEmbeddingProvider embeddings)
{
    private const int CandidatePool = 50;
    private const int RrfConstant = 60;

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        UserContext user,
        int topK = 8,
        CancellationToken ct = default)
    {
        var groups = new HashSet<string>(user.Groups, StringComparer.OrdinalIgnoreCase);

        // Security: restricted chunks are never scored, returned, or sent to the LLM.
        // Chunks with no groups are denied by default.
        var allowed = store.Snapshot(c => c.AllowedGroups.Length > 0 && groups.Overlaps(c.AllowedGroups));
        if (allowed.Count == 0) return Array.Empty<SearchHit>();

        var queryVector = (await embeddings.EmbedAsync(new[] { query }, ct))[0];

        var vectorRanked = allowed
            .Select(c => (c.Id, Score: Cosine(queryVector, c.Embedding)))
            .OrderByDescending(x => x.Score)
            .Take(CandidatePool)
            .Select(x => x.Id)
            .ToList();

        var keywordRanked = Bm25.Rank(query, allowed).Take(CandidatePool).ToList();

        var fused = new Dictionary<string, double>();
        AddRrfScores(fused, vectorRanked);
        AddRrfScores(fused, keywordRanked);

        var byId = allowed.ToDictionary(c => c.Id);

        return fused
            .OrderByDescending(kv => kv.Value)
            .Take(topK)
            .Select(kv =>
            {
                var c = byId[kv.Key];
                return new SearchHit(c.Id, c.Title, c.FilePath, c.ChunkIndex, c.Text, c.LastModifiedUtc, kv.Value);
            })
            .ToList();
    }

    private static void AddRrfScores(Dictionary<string, double> scores, IReadOnlyList<string> ranked)
    {
        for (int i = 0; i < ranked.Count; i++)
        {
            scores.TryGetValue(ranked[i], out var current);
            scores[ranked[i]] = current + 1.0 / (RrfConstant + i + 1);
        }
    }

    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length == 0 || a.Length != b.Length) return 0;

        double dot = 0, normA = 0, normB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        if (normA == 0 || normB == 0) return 0;
        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}

/// <summary>Okapi BM25 keyword ranking over a candidate set.</summary>
internal static class Bm25
{
    private const double K1 = 1.5;
    private const double B = 0.75;
    private static readonly Regex TokenPattern = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    public static List<string> Rank(string query, IReadOnlyList<IndexedChunk> docs)
    {
        var terms = Tokenize(query).Distinct().ToList();
        if (terms.Count == 0 || docs.Count == 0) return new List<string>();

        var tokenized = docs.Select(d => Tokenize(d.Text).ToList()).ToList();
        var termCounts = tokenized
            .Select(tokens => tokens.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count()))
            .ToList();
        var avgLength = Math.Max(1.0, tokenized.Average(t => t.Count));
        int n = docs.Count;

        var scores = new double[n];
        foreach (var term in terms)
        {
            int df = termCounts.Count(tc => tc.ContainsKey(term));
            if (df == 0) continue;

            double idf = Math.Log(1 + (n - df + 0.5) / (df + 0.5));
            for (int i = 0; i < n; i++)
            {
                if (!termCounts[i].TryGetValue(term, out var tf)) continue;
                double docLength = tokenized[i].Count;
                scores[i] += idf * (tf * (K1 + 1)) / (tf + K1 * (1 - B + B * docLength / avgLength));
            }
        }

        return Enumerable.Range(0, n)
            .Where(i => scores[i] > 0)
            .OrderByDescending(i => scores[i])
            .Select(i => docs[i].Id)
            .ToList();
    }

    public static IEnumerable<string> Tokenize(string text) =>
        TokenPattern.Matches(text.ToLowerInvariant()).Select(m => m.Value);
}
