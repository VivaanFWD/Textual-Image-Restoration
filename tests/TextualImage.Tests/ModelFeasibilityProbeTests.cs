using TextualImage.Core;

namespace TextualImage.Tests;

public sealed class ModelFeasibilityProbeTests
{
    [Fact]
    public void RunCpu_RejectsOversizedInputBeforeModelLoading()
    {
        var placeholderPath = Path.GetTempFileName();
        try
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                ModelFeasibilityProbe.RunCpu(placeholderPath, new[] { 1, 3, 2000, 2000 }));
        }
        finally
        {
            File.Delete(placeholderPath);
        }
    }
}
