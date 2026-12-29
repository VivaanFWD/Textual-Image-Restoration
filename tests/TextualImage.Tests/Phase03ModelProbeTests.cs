using System.Diagnostics;
using System.Text.Json;
using TextualImage.Core;
using Xunit.Abstractions;

namespace TextualImage.Tests;

[CollectionDefinition("Phase 03 model probes", DisableParallelization = true)]
public sealed class Phase03ModelProbeCollection
{
}

[Collection("Phase 03 model probes")]
public sealed class Phase03ModelProbeTests(ITestOutputHelper output)
{
    [Fact]
    public void Detector_LoadsAndRunsOnCpu_WithPinnedModel()
    {
        RunModelProbe("pp-ocrv6-small-det");
    }

    [Fact]
    public void Recognizer_LoadsAndRunsOnCpu_WithPinnedModel()
    {
        RunModelProbe("pp-ocrv6-small-rec");
    }

    private void RunModelProbe(string modelId)
    {
        var modelRoot = Environment.GetEnvironmentVariable("TEXTUALIMAGE_PHASE03_MODEL_ROOT");
        if (string.IsNullOrWhiteSpace(modelRoot))
        {
            throw new InvalidOperationException("Set TEXTUALIMAGE_PHASE03_MODEL_ROOT by running scripts\\Test.ps1 -Phase03.");
        }

        var manifestPath = Environment.GetEnvironmentVariable("TEXTUALIMAGE_PHASE03_MODEL_MANIFEST");
        if (string.IsNullOrWhiteSpace(manifestPath))
        {
            throw new InvalidOperationException("Set TEXTUALIMAGE_PHASE03_MODEL_MANIFEST by running scripts\\Test.ps1 -Phase03.");
        }

        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var model = document.RootElement
            .GetProperty("models")
            .EnumerateArray()
            .Single(candidate => candidate.GetProperty("model_id").GetString() == modelId);
        var modelRelativePath = model.GetProperty("local_path").GetString()
            ?? throw new InvalidDataException($"The model manifest has no local path for '{modelId}'.");
        var expectedHash = model.GetProperty("sha256").GetString()
            ?? throw new InvalidDataException($"The model manifest has no SHA-256 for '{modelId}'.");
        var inputShape = model.GetProperty("input_shape_nchw")
            .EnumerateArray()
            .Select(dimension => dimension.GetInt32())
            .ToArray();
        var modelPath = Path.GetFullPath(Path.Combine(modelRoot, modelRelativePath));
        var actualHash = ModelFeasibilityProbe.ComputeSha256(modelPath);

        Assert.Equal(expectedHash, actualHash);

        var metrics = ModelFeasibilityProbe.RunCpu(modelPath, inputShape);
        output.WriteLine(JsonSerializer.Serialize(new
        {
            model_id = modelId,
            repository = model.GetProperty("repository").GetString(),
            revision = model.GetProperty("revision").GetString(),
            sha256 = actualHash,
            input_shape_nchw = inputShape,
            execution_provider = "CPU",
            inference = metrics
        }));
    }
}
