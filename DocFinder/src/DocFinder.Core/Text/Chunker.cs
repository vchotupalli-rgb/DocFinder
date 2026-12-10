namespace DocFinder.Core.Text;

/// <summary>Splits text into overlapping pieces, preferring to break on word or sentence boundaries.</summary>
public static class Chunker
{
    public static List<string> Split(string text, int maxChars, int overlap)
    {
        if (maxChars <= 0) throw new ArgumentOutOfRangeException(nameof(maxChars));
        if (overlap < 0 || overlap >= maxChars) throw new ArgumentOutOfRangeException(nameof(overlap));

        var normalized = Normalize(text);
        var chunks = new List<string>();
        int start = 0;

        while (start < normalized.Length)
        {
            int end = Math.Min(start + maxChars, normalized.Length);

            if (end < normalized.Length)
            {
                // Look back up to 200 chars for a clean break point.
                int window = Math.Min(200, end - start);
                int brk = normalized.LastIndexOfAny(new[] { ' ', '\n', '.' }, end - 1, window);
                if (brk > start) end = brk + 1;
            }

            var piece = normalized[start..end].Trim();
            if (piece.Length > 0) chunks.Add(piece);

            if (end >= normalized.Length) break;
            start = Math.Max(end - overlap, start + 1);
        }

        return chunks;
    }

    public static string Normalize(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }
}
