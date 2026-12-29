using TextualImage.Core;

namespace TextualImage.Tests;

public sealed class PpOcrRecognizerTests
{
    [Fact]
    public void DecodeCtcGreedy_CollapsesRepeatsButResetsAfterBlank_AndMapsSpaceClass()
    {
        var decoded = PpOcrRecognizer.DecodeCtcGreedy(
            new[] { 1, 1, 0, 1, 2, 2, 0, 3 },
            new[] { "a", "b" });

        Assert.Equal("aab ", decoded);
    }
}
