using TextualImage.Core;

namespace TextualImage.Tests;

public sealed class PpOcrTextDetectorTests
{
    [Fact]
    public void DecodeScoreMap_ExpandsAcceptedBoxAndRejectsLowConfidenceAndTinyContours()
    {
        const int width = 64;
        const int height = 48;
        var scores = new float[width * height];
        Fill(scores, width, left: 10, top: 12, right: 29, bottom: 21, score: 0.8f);
        Fill(scores, width, left: 38, top: 12, right: 51, bottom: 23, score: 0.3f);
        Fill(scores, width, left: 3, top: 3, right: 4, bottom: 4, score: 0.8f);

        var detections = PpOcrTextDetector.DecodeScoreMap(scores, width, height);

        var detection = Assert.Single(detections);
        Assert.InRange(detection.Score, 0.79f, 0.81f);
        Assert.True(detection.Points.Min(point => point.X) < 10);
        Assert.True(detection.Points.Max(point => point.X) > 29);
        Assert.True(detection.Points.Min(point => point.Y) < 12);
        Assert.True(detection.Points.Max(point => point.Y) > 21);
    }

    private static void Fill(float[] scores, int width, int left, int top, int right, int bottom, float score)
    {
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                scores[(y * width) + x] = score;
            }
        }
    }
}
