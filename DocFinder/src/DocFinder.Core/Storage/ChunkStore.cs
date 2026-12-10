using System.Text.Json;

namespace DocFinder.Core.Storage;

/// <summary>
/// Thread-safe in-memory chunk store with JSON persistence.
/// Fine for prototypes and departmental scale. For production, back this with
/// Qdrant, pgvector, or Azure AI Search (see README).
/// </summary>
public sealed class ChunkStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<string, FileEntry> _files = new(StringComparer.OrdinalIgnoreCase);
    private List<IndexedChunk> _chunks = new();

    private ChunkStore(string path)
    {
        _path = path;
    }

    public static ChunkStore Open(string path)
    {
        var store = new ChunkStore(path);
        store.Load();
        return store;
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;

        var json = File.ReadAllText(_path);
        var snapshot = JsonSerializer.Deserialize<IndexSnapshotFile>(json) ?? new IndexSnapshotFile();
        _files = new Dictionary<string, FileEntry>(snapshot.Files, StringComparer.OrdinalIgnoreCase);
        _chunks = snapshot.Chunks;
    }

    public void Save()
    {
        lock (_gate)
        {
            var fullPath = Path.GetFullPath(_path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            var snapshot = new IndexSnapshotFile { Files = _files, Chunks = _chunks };
            var tmp = fullPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot));
            File.Move(tmp, fullPath, overwrite: true);   // atomic replace
        }
    }

    public FileEntry? GetFile(string path)
    {
        lock (_gate)
        {
            return _files.TryGetValue(path, out var entry) ? entry : null;
        }
    }

    public IReadOnlyList<string> TrackedFiles
    {
        get
        {
            lock (_gate)
            {
                return _files.Keys.ToList();
            }
        }
    }

    public void Replace(string filePath, FileEntry entry, IReadOnlyList<IndexedChunk> chunks)
    {
        lock (_gate)
        {
            _chunks.RemoveAll(c => c.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
            _chunks.AddRange(chunks);
            _files[filePath] = entry;
        }
    }

    public void Remove(string filePath)
    {
        lock (_gate)
        {
            _chunks.RemoveAll(c => c.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
            _files.Remove(filePath);
        }
    }

    /// <summary>Returns a copy of matching chunks so scoring runs outside the lock.</summary>
    public List<IndexedChunk> Snapshot(Func<IndexedChunk, bool> filter)
    {
        lock (_gate)
        {
            return _chunks.Where(filter).ToList();
        }
    }

    private sealed class IndexSnapshotFile
    {
        public Dictionary<string, FileEntry> Files { get; set; } = new();
        public List<IndexedChunk> Chunks { get; set; } = new();
    }
}
