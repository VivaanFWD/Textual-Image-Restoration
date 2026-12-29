using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OpenCvSharp;
using TextualImage.Core;
using Xunit.Abstractions;
using YamlDotNet.RepresentationModel;

namespace TextualImage.Tests;

[CollectionDefinition("Phase 03 real-image evaluation", DisableParallelization = true)]
public sealed class Phase03RecognitionEvaluationCollection
{
}

[Collection("Phase 03 real-image evaluation")]
public sealed class Phase03RecognitionEvaluationTests(ITestOutputHelper output)
{
    [Fact]
    public void Recognizer_EvaluatesLicensedGroundTruthWordCrops()
    {
        var modelRoot = RequiredEnvironmentVariable("TEXTUALIMAGE_PHASE03_MODEL_ROOT");
        var manifestPath = RequiredEnvironmentVariable("TEXTUALIMAGE_PHASE03_MODEL_MANIFEST");
        var datasetRoot = RequiredEnvironmentVariable("TEXTUALIMAGE_PHASE03_DATASET_ROOT");
        var modelManifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var model = modelManifest.RootElement.GetProperty("models")
            .EnumerateArray()
            .Single(candidate => candidate.GetProperty("model_id").GetString() == "pp-ocrv6-small-rec");
        var outputMapping = modelManifest.RootElement.GetProperty("recognizer_output_mapping");
        var modelPath = Path.GetFullPath(Path.Combine(modelRoot, model.GetProperty("local_path").GetString()!));
        var configPath = Path.GetFullPath(Path.Combine(modelRoot, "recognizer\\inference.yml"));
        var characterList = LoadCharacters(configPath);
        Assert.Equal(outputMapping.GetProperty("character_dictionary_count").GetInt32(), characterList.Count);
        Assert.True(outputMapping.GetProperty("use_space_char").GetBoolean());
        Assert.Equal(0, outputMapping.GetProperty("blank_class_index").GetInt32());
        Assert.Equal(characterList.Count + 1, outputMapping.GetProperty("space_class_index").GetInt32());
        var datasetManifestPath = Path.Combine(datasetRoot, "selected-subset.json");
        var annotationsPath = Path.Combine(datasetRoot, "test.jsonl.gz");
        var datasetManifest = JsonDocument.Parse(File.ReadAllText(datasetManifestPath));
        var selectedImages = datasetManifest.RootElement.GetProperty("images").EnumerateArray().ToArray();
        using var annotationsStream = File.OpenRead(annotationsPath);
        using var annotationsGzip = new GZipStream(annotationsStream, CompressionMode.Decompress);
        using var annotationsDocument = JsonDocument.Parse(annotationsGzip);
        var annotationsById = annotationsDocument.RootElement.GetProperty("annotations")
            .EnumerateArray()
            .Where(item => selectedImages.Any(image =>
                image.GetProperty("ImageID").GetString() == item.GetProperty("image_id").GetString()))
            .ToDictionary(item => item.GetProperty("image_id").GetString()!, item => item);
        Assert.Equal(selectedImages.Length, annotationsById.Count);

        using var recognizer = new PpOcrRecognizer(modelPath, characterList, intraOpThreads: 4);
        var timingMilliseconds = new List<double>();
        var allWords = new WordMetrics();
        var printedWords = new WordMetrics();
        var handwrittenWords = new WordMetrics();
        var warmupCompleted = false;
        var imageCount = 0;

        foreach (var imageRecord in selectedImages)
        {
            var imageId = imageRecord.GetProperty("ImageID").GetString()!;
            var imagePath = Path.GetFullPath(Path.Combine(datasetRoot, imageRecord.GetProperty("path").GetString()!));
            using var image = Cv2.ImRead(imagePath, ImreadModes.Color);
            Assert.False(image.Empty());
            Assert.Equal(imageRecord.GetProperty("width").GetInt32(), image.Width);
            Assert.Equal(imageRecord.GetProperty("height").GetInt32(), image.Height);

            var annotation = annotationsById[imageId];
            foreach (var paragraph in annotation.GetProperty("paragraphs").EnumerateArray())
            {
                foreach (var line in paragraph.GetProperty("lines").EnumerateArray())
                {
                    foreach (var word in line.GetProperty("words").EnumerateArray())
                    {
                        if (!word.GetProperty("legible").GetBoolean())
                        {
                            continue;
                        }

                        var expected = word.GetProperty("text").GetString() ?? string.Empty;
                        if (expected.Length == 0)
                        {
                            continue;
                        }

                        using var crop = CreateWordCrop(image, word.GetProperty("vertices"));
                        if (crop.Empty())
                        {
                            continue;
                        }

                        var input = PrepareRecognizerInput(crop);
                        if (!warmupCompleted)
                        {
                            recognizer.Recognize(input);
                            recognizer.Recognize(input);
                            warmupCompleted = true;
                        }

                        var timer = Stopwatch.StartNew();
                        var actual = recognizer.Recognize(input);
                        timer.Stop();
                        timingMilliseconds.Add(timer.Elapsed.TotalMilliseconds);

                        var target = expected.Normalize(NormalizationForm.FormC);
                        var prediction = actual.Normalize(NormalizationForm.FormC);
                        allWords.Add(target, prediction);
                        var category = word.GetProperty("handwritten").GetBoolean()
                            ? handwrittenWords
                            : printedWords;
                        category.Add(target, prediction);
                    }
                }
            }

            imageCount++;
        }

        Assert.True(warmupCompleted, "The selected dataset did not contain any eligible ground-truth word crops.");
        Assert.Equal(selectedImages.Length, imageCount);
        timingMilliseconds.Sort();
        using var process = Process.GetCurrentProcess();
        process.Refresh();

        output.WriteLine(JsonSerializer.Serialize(new
        {
            evaluation_id = "phase03-recognizer-ground-truth-word-crops",
            evaluation_version = "0.2.0",
            evaluation_scope = "recognition_only_ground_truth_word_crops",
            dataset_id = datasetManifest.RootElement.GetProperty("dataset_id").GetString(),
            dataset_version = datasetManifest.RootElement.GetProperty("subset_version").GetString(),
            selected_subset_sha256 = datasetManifest.RootElement.GetProperty("subset_content_sha256").GetString(),
            annotation_sha256 = datasetManifest.RootElement.GetProperty("annotation_file").GetProperty("sha256").GetString(),
            image_count = imageCount,
            character_dictionary_count = characterList.Count,
            ctc_mapping = new
            {
                source_repository = outputMapping.GetProperty("source_repository").GetString(),
                source_revision = outputMapping.GetProperty("source_revision").GetString(),
                configuration_file = outputMapping.GetProperty("configuration_file").GetString(),
                decoder_file = outputMapping.GetProperty("decoder_file").GetString(),
                decoder_revision = outputMapping.GetProperty("decoder_revision").GetString(),
                blank_class_index = outputMapping.GetProperty("blank_class_index").GetInt32(),
                space_class_index = outputMapping.GetProperty("space_class_index").GetInt32()
            },
            model_id = model.GetProperty("model_id").GetString(),
            model_revision = model.GetProperty("revision").GetString(),
            model_sha256 = ModelFeasibilityProbe.ComputeSha256(modelPath),
            runtime = "Microsoft.ML.OnnxRuntime 1.32.0 CPU",
            words = allWords.ToReport(),
            printed_words = printedWords.ToReport(),
            handwritten_words = handwrittenWords.ToReport(),
            inference_latency_ms = new
            {
                median = Percentile(timingMilliseconds, 0.5),
                p95 = Percentile(timingMilliseconds, 0.95)
            },
            process_working_set_bytes = process.WorkingSet64,
            process_peak_working_set_bytes = process.PeakWorkingSet64
        }));
    }

    private static IReadOnlyList<string> LoadCharacters(string configPath)
    {
        using var reader = File.OpenText(configPath);
        var yaml = new YamlStream();
        yaml.Load(reader);
        var root = (YamlMappingNode)yaml.Documents[0].RootNode;
        var postProcess = (YamlMappingNode)root.Children[new YamlScalarNode("PostProcess")];
        var dictionary = (YamlSequenceNode)postProcess.Children[new YamlScalarNode("character_dict")];
        return dictionary.Children
            .Select(node => ((YamlScalarNode)node).Value ?? throw new InvalidDataException("A character dictionary entry is empty."))
            .ToArray();
    }

    private static Mat CreateWordCrop(Mat image, JsonElement vertices)
    {
        var points = vertices.EnumerateArray()
            .Select(point => new Point2f(point[0].GetSingle(), point[1].GetSingle()))
            .ToArray();
        if (points.Length < 4)
        {
            return new Mat();
        }

        var rotated = Cv2.MinAreaRect(points);
        var corners = OrderCorners(rotated.Points());
        var width = Math.Max(Distance(corners[0], corners[1]), Distance(corners[3], corners[2]));
        var height = Math.Max(Distance(corners[0], corners[3]), Distance(corners[1], corners[2]));
        var cropWidth = (int)Math.Round(width);
        var cropHeight = (int)Math.Round(height);
        if (cropWidth < 2 || cropHeight < 2)
        {
            return new Mat();
        }

        var source = new[] { corners[0], corners[1], corners[2], corners[3] };
        var destination = new[]
        {
            new Point2f(0, 0),
            new Point2f(cropWidth - 1, 0),
            new Point2f(cropWidth - 1, cropHeight - 1),
            new Point2f(0, cropHeight - 1)
        };
        using var transform = Cv2.GetPerspectiveTransform(source, destination);
        var crop = new Mat();
        Cv2.WarpPerspective(image, crop, transform, new Size(cropWidth, cropHeight), InterpolationFlags.Linear, BorderTypes.Replicate);
        if (crop.Height > crop.Width)
        {
            Cv2.Rotate(crop, crop, RotateFlags.Rotate90Counterclockwise);
        }

        return crop;
    }

    private static Point2f[] OrderCorners(Point2f[] points)
    {
        var topLeft = points.MinBy(point => point.X + point.Y);
        var bottomRight = points.MaxBy(point => point.X + point.Y);
        var topRight = points.MaxBy(point => point.X - point.Y);
        var bottomLeft = points.MinBy(point => point.X - point.Y);
        return new[] { topLeft, topRight, bottomRight, bottomLeft };
    }

    private static double Distance(Point2f first, Point2f second)
    {
        var x = first.X - second.X;
        var y = first.Y - second.Y;
        return Math.Sqrt((x * x) + (y * y));
    }

    private static float[] PrepareRecognizerInput(Mat crop)
    {
        var resizedWidth = Math.Clamp(
            (int)Math.Ceiling(PpOcrRecognizer.InputHeight * (crop.Width / (double)crop.Height)),
            1,
            PpOcrRecognizer.InputWidth);
        using var resized = new Mat();
        Cv2.Resize(crop, resized, new Size(resizedWidth, PpOcrRecognizer.InputHeight), 0, 0, InterpolationFlags.Linear);
        var values = new float[PpOcrRecognizer.InputElementCount];
        Array.Fill(values, -1.0f);
        var planeSize = PpOcrRecognizer.InputHeight * PpOcrRecognizer.InputWidth;

        for (var y = 0; y < resized.Height; y++)
        {
            for (var x = 0; x < resized.Width; x++)
            {
                var pixel = resized.At<Vec3b>(y, x);
                var offset = (y * PpOcrRecognizer.InputWidth) + x;
                values[offset] = Normalize(pixel.Item0);
                values[planeSize + offset] = Normalize(pixel.Item1);
                values[(2 * planeSize) + offset] = Normalize(pixel.Item2);
            }
        }

        return values;
    }

    private static float Normalize(byte value) => (value / 255.0f - 0.5f) / 0.5f;

    private static double Percentile(IReadOnlyList<double> sortedValues, double percentile)
    {
        var index = (int)Math.Ceiling(percentile * sortedValues.Count) - 1;
        return sortedValues[Math.Clamp(index, 0, sortedValues.Count - 1)];
    }

    private static string RequiredEnvironmentVariable(string name)
    {
        return Environment.GetEnvironmentVariable(name)
            ?? throw new InvalidOperationException($"Set {name} by running scripts\\Test.ps1 -Phase03RealImages.");
    }

    private sealed class WordMetrics
    {
        public int Count { get; private set; }
        public int ExactMatches { get; private set; }
        public int EditDistance { get; private set; }
        public int GroundTruthCharacters { get; private set; }
        public int SpaceCharacterCount { get; private set; }

        public void Add(string expected, string actual)
        {
            Count++;
            SpaceCharacterCount += actual.Count(character => character == ' ');
            if (string.Equals(expected, actual, StringComparison.Ordinal))
            {
                ExactMatches++;
            }

            var expectedRunes = ToRunes(expected);
            var actualRunes = ToRunes(actual);
            EditDistance += CalculateEditDistance(expectedRunes, actualRunes);
            GroundTruthCharacters += expectedRunes.Length;
        }

        public object ToReport() => new
        {
            count = Count,
            exact_match_rate = Count == 0 ? 0 : (double)ExactMatches / Count,
            character_error_rate = GroundTruthCharacters == 0 ? 0 : (double)EditDistance / GroundTruthCharacters,
            space_character_count = SpaceCharacterCount
        };

        private static Rune[] ToRunes(string value)
        {
            var runes = new List<Rune>();
            foreach (var rune in value.EnumerateRunes())
            {
                runes.Add(rune);
            }

            return runes.ToArray();
        }

        private static int CalculateEditDistance(IReadOnlyList<Rune> expected, IReadOnlyList<Rune> actual)
        {
            var previous = Enumerable.Range(0, actual.Count + 1).ToArray();
            var current = new int[actual.Count + 1];
            for (var expectedIndex = 1; expectedIndex <= expected.Count; expectedIndex++)
            {
                current[0] = expectedIndex;
                for (var actualIndex = 1; actualIndex <= actual.Count; actualIndex++)
                {
                    var substitution = previous[actualIndex - 1] +
                        (expected[expectedIndex - 1] == actual[actualIndex - 1] ? 0 : 1);
                    current[actualIndex] = Math.Min(
                        Math.Min(previous[actualIndex] + 1, current[actualIndex - 1] + 1),
                        substitution);
                }

                (previous, current) = (current, previous);
            }

            return previous[actual.Count];
        }
    }
}
