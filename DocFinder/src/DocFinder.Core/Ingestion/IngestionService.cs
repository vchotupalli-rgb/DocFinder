namespace DocFinder.Core.Ingestion;

/// <summary>
/// Scans configured folders, extracts text, chunks and embeds changed files,
/// and removes chunks for files that were deleted or moved out of a source.
/// </summary>
public sealed class IngestionService(
    ChunkStore store,
    IEmbeddingProvider embeddings,
    ChunkingOptions chunking,
    ILogger<IngestionService> logger)
{
    private static readonly string[] SupportedExtensions = { ".pdf", ".docx", ".xlsx" };
    private const int EmbedBatchSize = 64;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    public async Task SyncAsync(IEnumerable<SourceConfig> sources, CancellationToken ct = default)
    {
        // Prevents the scheduled worker and an admin-triggered sync from running at once.
        await _syncLock.WaitAsync(ct);
        try
        {
            foreach (var source in sources)
            {
                await SyncSourceAsync(source, ct);
            }
            store.Save();
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task SyncSourceAsync(SourceConfig source, CancellationToken ct)
    {
        if (!Directory.Exists(source.Path))
        {
            logger.LogWarning("Source '{Name}' path not found: {Path}", source.Name, source.Path);
            return;
        }

        var root = Path.GetFullPath(source.Path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var groups = source.AllowedGroups.ToArray();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in Directory.EnumerateFiles(source.Path, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();

            var path = Path.GetFullPath(raw);
            var fileName = Path.GetFileName(path);
            var ext = Path.GetExtension(path).ToLowerInvariant();

            // Skip Office lock files and unsupported types.
            if (fileName.StartsWith("~$") || !SupportedExtensions.Contains(ext)) continue;

            seen.Add(path);

            // Delta check: skip unless the file or its access groups changed.
            var modified = File.GetLastWriteTimeUtc(path);
            var existing = store.GetFile(path);
            if (existing is not null
                && existing.LastModifiedUtc == modified
                && existing.AllowedGroups.SequenceEqual(groups, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                await IngestFileAsync(path, groups, modified, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Failed to ingest {Path}", path);
            }
        }

        // Remove index entries for files that no longer exist under this source.
        foreach (var tracked in store.TrackedFiles)
        {
            if (tracked.StartsWith(root, StringComparison.OrdinalIgnoreCase) && !seen.Contains(tracked))
            {
                store.Remove(tracked);
                logger.LogInformation("Removed deleted file from index: {Path}", tracked);
            }
        }
    }

    public async Task IngestFileAsync(string path, string[] groups, DateTime modifiedUtc, CancellationToken ct = default)
    {
        var text = TextExtractor.Extract(path);
        var pieces = Chunker.Split(text, chunking.MaxChars, chunking.Overlap);

        if (pieces.Count == 0)
        {
            logger.LogWarning("No extractable text in {Path} (scanned PDF? OCR may be needed)", path);
        }

        var docId = DocumentId(path);
        var title = Path.GetFileNameWithoutExtension(path);
        var vectors = new List<float[]>(pieces.Count);

        for (int i = 0; i < pieces.Count; i += EmbedBatchSize)
        {
            var batch = pieces.Skip(i).Take(EmbedBatchSize).ToList();
            vectors.AddRange(await embeddings.EmbedAsync(batch, ct));
        }

        var chunks = new List<IndexedChunk>(pieces.Count);
        for (int i = 0; i < pieces.Count; i++)
        {
            chunks.Add(new IndexedChunk
            {
                Id = $"{docId}:{i}",
                DocumentId = docId,
                Title = title,
                FilePath = path,
                ChunkIndex = i,
                Text = pieces[i],
                AllowedGroups = groups,
                LastModifiedUtc = modifiedUtc,
                Embedding = vectors[i]
            });
        }

        // Replaces prior chunks for this file, so each file has exactly one current version.
        store.Replace(path, new FileEntry { LastModifiedUtc = modifiedUtc, AllowedGroups = groups }, chunks);
        logger.LogInformation("Indexed {Path} ({Count} chunks)", path, chunks.Count);
    }

    private static string DocumentId(string path)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
        return Convert.ToHexString(hash.AsSpan(0, 8));
    }
}
