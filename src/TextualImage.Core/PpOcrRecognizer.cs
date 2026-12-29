using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace TextualImage.Core;

public sealed class PpOcrRecognizer : IDisposable
{
    public const int InputHeight = 48;
    public const int InputWidth = 320;
    public const int InputElementCount = 3 * InputHeight * InputWidth;

    private readonly InferenceSession session;
    private readonly string inputName;
    private readonly IReadOnlyList<string> characters;
    private readonly int timeSteps;

    public PpOcrRecognizer(
        string modelPath,
        IReadOnlyList<string> characters,
        int intraOpThreads = 4)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentNullException.ThrowIfNull(characters);
        if (characters.Count == 0 || characters.Any(string.IsNullOrEmpty))
        {
            throw new ArgumentException("The recognizer character dictionary must contain non-empty entries.", nameof(characters));
        }

        if (intraOpThreads < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(intraOpThreads));
        }

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("The pinned recognition model was not found.", modelPath);
        }

        this.characters = characters.ToArray();
        using var options = new SessionOptions
        {
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Min(intraOpThreads, Environment.ProcessorCount),
            InterOpNumThreads = 1
        };
        session = new InferenceSession(modelPath, options);

        if (session.InputMetadata.Count != 1 || session.OutputMetadata.Count != 1)
        {
            session.Dispose();
            throw new InvalidDataException("The pinned PP-OCR recognizer must have exactly one input and one output.");
        }

        var input = session.InputMetadata.Single();
        if (input.Value.ElementType != typeof(float) ||
            input.Value.Dimensions.Length != 4 ||
            input.Value.Dimensions.Where((dimension, index) =>
                dimension > 0 && dimension != new[] { 1, 3, InputHeight, InputWidth }[index]).Any())
        {
            var actualShape = string.Join("x", input.Value.Dimensions);
            session.Dispose();
            throw new InvalidDataException($"The pinned PP-OCR recognizer input must be compatible with float NCHW [1,3,48,320]; actual input is {input.Value.ElementType} [{actualShape}].");
        }

        var output = session.OutputMetadata.Single().Value;
        if (output.ElementType != typeof(float) ||
            output.Dimensions.Length != 3 ||
            output.Dimensions[0] == 0 ||
            (output.Dimensions[0] > 0 && output.Dimensions[0] != 1) ||
            output.Dimensions[1] == 0 ||
            output.Dimensions[2] == 0 ||
            (output.Dimensions[2] > 0 && output.Dimensions[2] != this.characters.Count + 2))
        {
            var actualShape = string.Join("x", output.Dimensions);
            session.Dispose();
            throw new InvalidDataException(
                $"The recognizer output shape [{actualShape}] is incompatible with a {this.characters.Count}-entry dictionary, a CTC blank, and a space class.");
        }

        inputName = input.Key;
        timeSteps = output.Dimensions[1] > 0 ? output.Dimensions[1] : 0;
    }

    public string Recognize(float[] normalizedNchw)
    {
        ArgumentNullException.ThrowIfNull(normalizedNchw);
        if (normalizedNchw.Length != InputElementCount)
        {
            throw new ArgumentException($"Expected exactly {InputElementCount} normalized input values.", nameof(normalizedNchw));
        }

        var tensor = new DenseTensor<float>(normalizedNchw, new[] { 1, 3, InputHeight, InputWidth });
        var input = NamedOnnxValue.CreateFromTensor(inputName, tensor);
        using var outputs = session.Run(new[] { input });
        if (outputs.Count != 1)
        {
            throw new InvalidDataException("The recognizer returned an unexpected number of output tensors.");
        }

        var output = outputs.Single().AsTensor<float>();
        if (output.Dimensions.Length != 3 ||
            output.Dimensions[0] != 1 ||
            output.Dimensions[1] < 1 ||
            (timeSteps > 0 && output.Dimensions[1] != timeSteps) ||
            output.Dimensions[2] != characters.Count + 2)
        {
            throw new InvalidDataException("The recognizer returned an output tensor with an unexpected shape.");
        }

        using var values = ((IEnumerable<float>)output).GetEnumerator();
        var actualTimeSteps = output.Dimensions[1];
        var bestIndices = new int[actualTimeSteps];
        for (var step = 0; step < actualTimeSteps; step++)
        {
            var bestIndex = 0;
            var bestValue = float.NegativeInfinity;
            for (var classIndex = 0; classIndex < characters.Count + 2; classIndex++)
            {
                if (!values.MoveNext())
                {
                    throw new InvalidDataException("The recognizer returned a truncated output tensor.");
                }

                var value = values.Current;
                if (!float.IsFinite(value))
                {
                    throw new InvalidDataException("The recognizer returned a non-finite score.");
                }

                if (value > bestValue)
                {
                    bestValue = value;
                    bestIndex = classIndex;
                }
            }

            bestIndices[step] = bestIndex;
        }

        return DecodeCtcGreedy(bestIndices, characters);
    }

    public static string DecodeCtcGreedy(
        IReadOnlyList<int> classIndices,
        IReadOnlyList<string> characters)
    {
        ArgumentNullException.ThrowIfNull(classIndices);
        ArgumentNullException.ThrowIfNull(characters);
        var decoded = new System.Text.StringBuilder();
        var previousIndex = -1;
        foreach (var classIndex in classIndices)
        {
            if (classIndex < 0 || classIndex > characters.Count + 1)
            {
                throw new ArgumentOutOfRangeException(nameof(classIndices), "A CTC class index is outside the configured dictionary.");
            }

            if (classIndex != 0 && classIndex != previousIndex)
            {
                decoded.Append(classIndex <= characters.Count
                    ? characters[classIndex - 1]
                    : " "); // PP-OCRv6 enables use_space_char; the space follows the dictionary.
            }

            previousIndex = classIndex;
        }

        return decoded.ToString();
    }

    public void Dispose()
    {
        session.Dispose();
    }
}
