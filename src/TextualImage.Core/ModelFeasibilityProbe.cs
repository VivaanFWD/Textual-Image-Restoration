using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace TextualImage.Core;

public sealed record ModelFeasibilityMetrics(
    string InputName,
    string InputShape,
    IReadOnlyList<string> OutputShapes,
    double ModelLoadMilliseconds,
    double FirstInferenceMilliseconds,
    double WarmInferenceMedianMilliseconds,
    double WarmInferenceP95Milliseconds,
    long ProcessWorkingSetBytes,
    long ProcessPeakWorkingSetBytes);

public static class ModelFeasibilityProbe
{
    private const long MaximumInputElements = 4_000_000;

    public static ModelFeasibilityMetrics RunCpu(
        string modelPath,
        IReadOnlyList<int> inputShape,
        int warmupIterations = 2,
        int measuredIterations = 10)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentNullException.ThrowIfNull(inputShape);

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("The pinned ONNX model file was not found.", modelPath);
        }

        if (inputShape.Count != 4 ||
            inputShape[0] != 1 ||
            inputShape[1] != 3 ||
            inputShape.Any(dimension => dimension <= 0))
        {
            throw new ArgumentException("The feasibility input must be a positive NCHW tensor with batch 1 and 3 channels.", nameof(inputShape));
        }

        if (warmupIterations < 0 || measuredIterations < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(measuredIterations), "Use non-negative warmups and at least one measured inference.");
        }

        var elementCount = inputShape.Aggregate(1L, (count, dimension) => checked(count * dimension));
        if (elementCount > MaximumInputElements)
        {
            throw new ArgumentOutOfRangeException(nameof(inputShape), "The probe tensor exceeds the bounded feasibility input size.");
        }

        using var options = new SessionOptions
        {
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Min(4, Environment.ProcessorCount),
            InterOpNumThreads = 1
        };

        using var process = Process.GetCurrentProcess();
        var loadTimer = Stopwatch.StartNew();
        using var session = new InferenceSession(modelPath, options);
        loadTimer.Stop();

        if (session.InputMetadata.Count != 1)
        {
            throw new InvalidDataException("The pinned feasibility models are expected to expose one input tensor.");
        }

        var input = session.InputMetadata.Single();
        if (input.Value.ElementType != typeof(float))
        {
            throw new InvalidDataException($"The model input '{input.Key}' is not a float tensor.");
        }

        var modelShape = input.Value.Dimensions;
        if (modelShape.Length != inputShape.Count ||
            modelShape.Where((dimension, index) => dimension > 0 && dimension != inputShape[index]).Any())
        {
            throw new InvalidDataException(
                $"The configured input shape {FormatShape(inputShape)} is incompatible with model input '{input.Key}' ({FormatShape(modelShape)}).");
        }

        var tensor = new DenseTensor<float>(new float[checked((int)elementCount)], inputShape.ToArray());
        var inputValue = NamedOnnxValue.CreateFromTensor(input.Key, tensor);

        var firstInferenceTimer = Stopwatch.StartNew();
        var firstOutputShapes = RunAndValidate(session, inputValue);
        firstInferenceTimer.Stop();

        for (var index = 0; index < warmupIterations; index++)
        {
            RunAndValidate(session, inputValue);
        }

        var timings = new double[measuredIterations];
        for (var index = 0; index < measuredIterations; index++)
        {
            var timer = Stopwatch.StartNew();
            var outputShapes = RunAndValidate(session, inputValue);
            timer.Stop();
            timings[index] = timer.Elapsed.TotalMilliseconds;
            if (!outputShapes.SequenceEqual(firstOutputShapes, StringComparer.Ordinal))
            {
                throw new InvalidDataException("The model returned inconsistent output shapes during repeated inference.");
            }
        }

        Array.Sort(timings);
        process.Refresh();

        return new ModelFeasibilityMetrics(
            input.Key,
            FormatShape(inputShape),
            firstOutputShapes,
            loadTimer.Elapsed.TotalMilliseconds,
            firstInferenceTimer.Elapsed.TotalMilliseconds,
            Percentile(timings, 0.5),
            Percentile(timings, 0.95),
            process.WorkingSet64,
            process.PeakWorkingSet64);
    }

    public static string ComputeSha256(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static IReadOnlyList<string> RunAndValidate(InferenceSession session, NamedOnnxValue input)
    {
        using var outputs = session.Run(new[] { input });
        if (outputs.Count == 0)
        {
            throw new InvalidDataException("The ONNX model returned no output tensors.");
        }

        var outputShapes = new List<string>(outputs.Count);
        foreach (var output in outputs)
        {
            var tensor = output.AsTensor<float>();
            if (tensor.Any(value => !float.IsFinite(value)))
            {
                throw new InvalidDataException($"The ONNX model returned non-finite values in output '{output.Name}'.");
            }

            outputShapes.Add($"{output.Name}:{FormatShape(tensor.Dimensions.ToArray())}");
        }

        return outputShapes;
    }

    private static double Percentile(IReadOnlyList<double> sortedValues, double percentile)
    {
        var index = (int)Math.Ceiling(percentile * sortedValues.Count) - 1;
        return sortedValues[Math.Clamp(index, 0, sortedValues.Count - 1)];
    }

    private static string FormatShape(IEnumerable<int> dimensions)
    {
        return string.Join("x", dimensions);
    }
}
