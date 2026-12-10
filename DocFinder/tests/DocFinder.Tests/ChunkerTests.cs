using DocFinder.Core.Text;
using Xunit;

namespace DocFinder.Tests;

public class ChunkerTests
{
    [Fact]
    public void Split_RespectsMaxLength_AndProducesMultipleChunks()
    {
        var text = string.Join(" ", Enumerable.Repeat("word", 500));

        var chunks = Chunker.Split(text, maxChars: 200, overlap: 20);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Length <= 200));
    }

    [Fact]
    public void Split_EmptyText_ReturnsNoChunks()
    {
        Assert.Empty(Chunker.Split("   \n  ", maxChars: 100, overlap: 10));
    }
}
