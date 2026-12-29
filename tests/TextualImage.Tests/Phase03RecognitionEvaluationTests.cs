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

    [Fact]
    public void DetectorAndRecognizer_EvaluatesFullImages()
    {
        var modelRoot = RequiredEnvironmentVariable("TEXTUALIMAGE_PHASE03_MODEL_ROOT");
        var manifestPath = RequiredEnvironmentVariable("TEXTUALIMAGE_PHASE03_MODEL_MANIFEST");
        var datasetRoot = RequiredEnvironmentVariable("TEXTUALIMAGE_PHASE03_DATASET_ROOT");
        using var modelManifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var models = modelManifest.RootElement.GetProperty("models").EnumerateArray().ToArray();
        var detectorModel = models.Single(candidate => candidate.GetProperty("model_id").GetString() == "pp-ocrv6-small-det");
        var recognizerModel = models.Single(candidate => candidate.GetProperty("model_id").GetString() == "pp-ocrv6-small-rec");
        var detectorPreprocessing = modelManifest.RootElement.GetProperty("detector_preprocessing");
        var detectorPostprocessing = modelManifest.RootElement.GetProperty("detector_postprocessing");
        Assert.Equal(PpOcrTextDetector.DefaultLimitSideLength, detectorPreprocessing.GetProperty("limit_side_length").GetInt32());
        Assert.Equal("min", detectorPreprocessing.GetProperty("limit_type").GetString());
        Assert.Equal(4000, detectorPreprocessing.GetProperty("maximum_side_length").GetInt32());
        Assert.Equal(32, detectorPreprocessing.GetProperty("resize_alignment").GetInt32());
        Assert.Equal("paddleocr_det_resize_for_test_default", detectorPreprocessing.GetProperty("strategy").GetString());
        Assert.Equal(new[] { 0.485f, 0.456f, 0.406f }, detectorPreprocessing.GetProperty("mean").EnumerateArray().Select(value => value.GetSingle()).ToArray());
        Assert.Equal(new[] { 0.229f, 0.224f, 0.225f }, detectorPreprocessing.GetProperty("std").EnumerateArray().Select(value => value.GetSingle()).ToArray());

        var detectorPath = Path.GetFullPath(Path.Combine(modelRoot, detectorModel.GetProperty("local_path").GetString()!));
        var recognizerPath = Path.GetFullPath(Path.Combine(modelRoot, recognizerModel.GetProperty("local_path").GetString()!));
        var recognizerConfigPath = Path.GetFullPath(Path.Combine(modelRoot, "recognizer\\inference.yml"));
        var characters = LoadCharacters(recognizerConfigPath);
        var outputMapping = modelManifest.RootElement.GetProperty("recognizer_output_mapping");
        Assert.Equal(outputMapping.GetProperty("character_dictionary_count").GetInt32(), characters.Count);

        var datasetManifestPath = Path.Combine(datasetRoot, "selected-subset.json");
        var annotationsPath = Path.Combine(datasetRoot, "test.jsonl.gz");
        using var datasetManifest = JsonDocument.Parse(File.ReadAllText(datasetManifestPath));
        var selectedImages = datasetManifest.RootElement.GetProperty("images").EnumerateArray().ToArray();
        using var annotationsStream = File.OpenRead(annotationsPath);
        using var annotationsGzip = new GZipStream(annotationsStream, CompressionMode.Decompress);
        using var annotationsDocument = JsonDocument.Parse(annotationsGzip);
        var selectedImageIds = selectedImages
            .Select(image => image.GetProperty("ImageID").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        var annotationsById = annotationsDocument.RootElement.GetProperty("annotations")
            .EnumerateArray()
            .Where(item => selectedImageIds.Contains(item.GetProperty("image_id").GetString()!))
            .ToDictionary(item => item.GetProperty("image_id").GetString()!, item => item);
        Assert.Equal(selectedImages.Length, annotationsById.Count);

        using var detector = new PpOcrTextDetector(
            detectorPath,
            detectorPostprocessing.GetProperty("threshold").GetSingle(),
            detectorPostprocessing.GetProperty("box_threshold").GetSingle(),
            detectorPostprocessing.GetProperty("max_candidates").GetInt32(),
            detectorPostprocessing.GetProperty("unclip_ratio").GetSingle(),
            intraOpThreads: 4);
        using var recognizer = new PpOcrRecognizer(recognizerPath, characters, intraOpThreads: 4);

        var metrics = new FullImageMetrics();
        var detectionLatencyMilliseconds = new List<double>();
        var recognitionLatencyMilliseconds = new List<double>();
        var pipelineLatencyMilliseconds = new List<double>();
        var detectorWarmed = false;
        var recognizerWarmed = false;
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
            var groundTruthLines = new List<GroundTruthLine>();
            var ignoredPolygons = new List<Point2f[]>();
            foreach (var paragraph in annotation.GetProperty("paragraphs").EnumerateArray())
            {
                foreach (var line in paragraph.GetProperty("lines").EnumerateArray())
                {
                    var polygon = ReadVertices(line.GetProperty("vertices"));
                    var text = line.GetProperty("text").GetString() ?? string.Empty;
                    if (line.GetProperty("legible").GetBoolean() && !string.IsNullOrWhiteSpace(text))
                    {
                        groundTruthLines.Add(new GroundTruthLine(text.Normalize(NormalizationForm.FormC), polygon));
                    }
                    else
                    {
                        ignoredPolygons.Add(polygon);
                    }
                }
            }

            IReadOnlyList<PpOcrDetection>? warmupDetections = null;
            if (!detectorWarmed)
            {
                warmupDetections = detector.Detect(image);
                detector.Detect(image);
                detectorWarmed = true;
            }

            if (!recognizerWarmed)
            {
                warmupDetections ??= detector.Detect(image);
                foreach (var detection in warmupDetections)
                {
                    using var crop = CreateWordCrop(image, detection.Points);
                    if (crop.Empty())
                    {
                        continue;
                    }

                    var warmupInput = PrepareRecognizerInput(crop);
                    recognizer.Recognize(warmupInput);
                    recognizer.Recognize(warmupInput);
                    recognizerWarmed = true;
                    break;
                }
            }

            var pipelineTimer = Stopwatch.StartNew();
            var detectionTimer = Stopwatch.StartNew();
            var detections = detector.Detect(image);
            detectionTimer.Stop();
            detectionLatencyMilliseconds.Add(detectionTimer.Elapsed.TotalMilliseconds);

            var recognizedLines = new List<RecognizedLine>(detections.Count);
            foreach (var detection in detections)
            {
                using var crop = CreateWordCrop(image, detection.Points);
                if (crop.Empty())
                {
                    recognizedLines.Add(new RecognizedLine(detection.Points, string.Empty));
                    continue;
                }

                var input = PrepareRecognizerInput(crop);
                var recognitionTimer = Stopwatch.StartNew();
                var text = recognizer.Recognize(input);
                recognitionTimer.Stop();
                recognitionLatencyMilliseconds.Add(recognitionTimer.Elapsed.TotalMilliseconds);
                recognizedLines.Add(new RecognizedLine(detection.Points, text.Normalize(NormalizationForm.FormC)));
            }

            pipelineTimer.Stop();
            pipelineLatencyMilliseconds.Add(pipelineTimer.Elapsed.TotalMilliseconds);
            metrics.Add(groundTruthLines, ignoredPolygons, recognizedLines, iouThreshold: 0.5);
            imageCount++;
        }

        Assert.True(detectorWarmed, "The selected images did not complete detector warmup.");
        Assert.True(recognizerWarmed, "The selected images contained no detector crop for recognizer warmup.");
        Assert.Equal(selectedImages.Length, imageCount);
        Assert.True(metrics.GroundTruthLineCount > 0, "The selected images contained no eligible ground-truth text lines.");
        detectionLatencyMilliseconds.Sort();
        recognitionLatencyMilliseconds.Sort();
        pipelineLatencyMilliseconds.Sort();
        using var process = Process.GetCurrentProcess();
        process.Refresh();

        output.WriteLine(JsonSerializer.Serialize(new
        {
            evaluation_id = "phase03-detector-recognizer-full-image",
            evaluation_version = "0.1.0",
            evaluation_scope = "full_image_detection_and_recognition",
            dataset_id = datasetManifest.RootElement.GetProperty("dataset_id").GetString(),
            dataset_version = datasetManifest.RootElement.GetProperty("subset_version").GetString(),
            selected_subset_sha256 = datasetManifest.RootElement.GetProperty("subset_content_sha256").GetString(),
            annotation_sha256 = datasetManifest.RootElement.GetProperty("annotation_file").GetProperty("sha256").GetString(),
            image_count = imageCount,
            detector_id = detectorModel.GetProperty("model_id").GetString(),
            detector_revision = detectorModel.GetProperty("revision").GetString(),
            detector_sha256 = ModelFeasibilityProbe.ComputeSha256(detectorPath),
            detector_preprocessing = detectorPreprocessing,
            detector_postprocessing = detectorPostprocessing,
            recognizer_id = recognizerModel.GetProperty("model_id").GetString(),
            recognizer_revision = recognizerModel.GetProperty("revision").GetString(),
            recognizer_sha256 = ModelFeasibilityProbe.ComputeSha256(recognizerPath),
            recognizer_ctc_space_class_index = outputMapping.GetProperty("space_class_index").GetInt32(),
            runtime = "Microsoft.ML.OnnxRuntime 1.32.0 CPU",
            iou_threshold = 0.5,
            metrics = metrics.ToReport(),
            detection_latency_ms = new
            {
                median = Percentile(detectionLatencyMilliseconds, 0.5),
                p95 = Percentile(detectionLatencyMilliseconds, 0.95)
            },
            recognition_latency_ms = new
            {
                median = Percentile(recognitionLatencyMilliseconds, 0.5),
                p95 = Percentile(recognitionLatencyMilliseconds, 0.95)
            },
            pipeline_latency_ms_per_image = new
            {
                median = Percentile(pipelineLatencyMilliseconds, 0.5),
                p95 = Percentile(pipelineLatencyMilliseconds, 0.95)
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
        return CreateWordCrop(image, ReadVertices(vertices));
    }

    private static Mat CreateWordCrop(Mat image, IReadOnlyList<Point2f> vertices)
    {
        var points = vertices.ToArray();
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

    private static Point2f[] ReadVertices(JsonElement vertices)
    {
        var points = vertices.EnumerateArray()
            .Select(point => new Point2f(point[0].GetSingle(), point[1].GetSingle()))
            .ToArray();
        if (points.Length < 3)
        {
            throw new InvalidDataException("A pinned text polygon has fewer than three vertices.");
        }

        return points;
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
            ?? throw new InvalidOperationException($"Set {name} by running scripts\\Test.ps1 -Phase03RealImages or -Phase03EndToEnd.");
    }

    private sealed record GroundTruthLine(string Text, Point2f[] Points);

    private sealed record RecognizedLine(Point2f[] Points, string Text);

    private sealed class FullImageMetrics
    {
        private int truePositiveCount;
        private int falsePositiveCount;
        private int falseNegativeCount;
        private int ignoredDetectionCount;
        private int matchedLineCount;
        private int matchedLineExactCount;
        private int endToEndLineExactCount;
        private int totalEditDistance;
        private int totalGroundTruthCharacters;

        public int GroundTruthLineCount { get; private set; }

        public void Add(
            IReadOnlyList<GroundTruthLine> groundTruth,
            IReadOnlyList<Point2f[]> ignoredPolygons,
            IReadOnlyList<RecognizedLine> detections,
            double iouThreshold)
        {
            GroundTruthLineCount += groundTruth.Count;
            var candidates = new List<(int GroundTruthIndex, int DetectionIndex, double IntersectionOverUnion)>();
            for (var groundTruthIndex = 0; groundTruthIndex < groundTruth.Count; groundTruthIndex++)
            {
                for (var detectionIndex = 0; detectionIndex < detections.Count; detectionIndex++)
                {
                    var iou = PolygonIntersectionOverUnion(groundTruth[groundTruthIndex].Points, detections[detectionIndex].Points);
                    if (iou >= iouThreshold)
                    {
                        candidates.Add((groundTruthIndex, detectionIndex, iou));
                    }
                }
            }

            candidates.Sort((left, right) => right.IntersectionOverUnion.CompareTo(left.IntersectionOverUnion));
            var matchedGroundTruth = new bool[groundTruth.Count];
            var matchedDetections = new bool[detections.Count];
            var detectionForGroundTruth = Enumerable.Repeat(-1, groundTruth.Count).ToArray();
            foreach (var candidate in candidates)
            {
                if (matchedGroundTruth[candidate.GroundTruthIndex] || matchedDetections[candidate.DetectionIndex])
                {
                    continue;
                }

                matchedGroundTruth[candidate.GroundTruthIndex] = true;
                matchedDetections[candidate.DetectionIndex] = true;
                detectionForGroundTruth[candidate.GroundTruthIndex] = candidate.DetectionIndex;
            }

            truePositiveCount += matchedGroundTruth.Count(matched => matched);
            falseNegativeCount += matchedGroundTruth.Count(matched => !matched);
            for (var detectionIndex = 0; detectionIndex < detections.Count; detectionIndex++)
            {
                if (matchedDetections[detectionIndex])
                {
                    continue;
                }

                var overlapsIgnoredPolygon = ignoredPolygons.Any(polygon =>
                    PolygonIntersectionOverUnion(polygon, detections[detectionIndex].Points) >= iouThreshold);
                if (overlapsIgnoredPolygon)
                {
                    ignoredDetectionCount++;
                }
                else
                {
                    falsePositiveCount++;
                }
            }

            for (var groundTruthIndex = 0; groundTruthIndex < groundTruth.Count; groundTruthIndex++)
            {
                var target = ToRunes(groundTruth[groundTruthIndex].Text);
                var detectionIndex = detectionForGroundTruth[groundTruthIndex];
                var prediction = detectionIndex >= 0
                    ? detections[detectionIndex].Text
                    : string.Empty;
                var actual = ToRunes(prediction);
                var editDistance = CalculateEditDistance(target, actual);
                totalEditDistance += editDistance;
                totalGroundTruthCharacters += target.Length;

                if (string.Equals(groundTruth[groundTruthIndex].Text, prediction, StringComparison.Ordinal))
                {
                    endToEndLineExactCount++;
                    if (detectionIndex >= 0)
                    {
                        matchedLineExactCount++;
                    }
                }

                if (detectionIndex >= 0)
                {
                    matchedLineCount++;
                }
            }
        }

        public object ToReport()
        {
            var precision = truePositiveCount + falsePositiveCount == 0
                ? 0
                : (double)truePositiveCount / (truePositiveCount + falsePositiveCount);
            var recall = GroundTruthLineCount == 0
                ? 0
                : (double)truePositiveCount / GroundTruthLineCount;
            var f1 = precision + recall == 0 ? 0 : 2 * precision * recall / (precision + recall);

            return new
            {
                ground_truth_lines = GroundTruthLineCount,
                true_positives = truePositiveCount,
                false_positives = falsePositiveCount,
                false_negatives = falseNegativeCount,
                ignored_detections = ignoredDetectionCount,
                detection_precision = precision,
                detection_recall = recall,
                detection_f1 = f1,
                end_to_end_line_exact_match_rate = GroundTruthLineCount == 0
                    ? 0
                    : (double)endToEndLineExactCount / GroundTruthLineCount,
                matched_line_exact_match_rate = matchedLineCount == 0
                    ? 0
                    : (double)matchedLineExactCount / matchedLineCount,
                end_to_end_character_error_rate = totalGroundTruthCharacters == 0
                    ? 0
                    : (double)totalEditDistance / totalGroundTruthCharacters
            };
        }

        private static Rune[] ToRunes(string value) => value.EnumerateRunes().ToArray();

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

        private static double PolygonIntersectionOverUnion(IReadOnlyList<Point2f> first, IReadOnlyList<Point2f> second)
        {
            var firstArea = Math.Abs(SignedArea(first));
            var secondArea = Math.Abs(SignedArea(second));
            if (firstArea <= 0 || secondArea <= 0)
            {
                return 0;
            }

            var intersectionArea = IntersectionArea(first, second);
            var unionArea = firstArea + secondArea - intersectionArea;
            return unionArea <= 0 ? 0 : intersectionArea / unionArea;
        }

        private static double IntersectionArea(IReadOnlyList<Point2f> subject, IReadOnlyList<Point2f> clip)
        {
            var output = subject.ToList();
            var orientation = SignedArea(clip) >= 0 ? 1.0 : -1.0;
            for (var edgeIndex = 0; edgeIndex < clip.Count && output.Count > 0; edgeIndex++)
            {
                var edgeStart = clip[edgeIndex];
                var edgeEnd = clip[(edgeIndex + 1) % clip.Count];
                var input = output;
                output = new List<Point2f>();
                var previous = input[^1];
                var previousDistance = orientation * Cross(edgeStart, edgeEnd, previous);
                foreach (var current in input)
                {
                    var currentDistance = orientation * Cross(edgeStart, edgeEnd, current);
                    var previousInside = previousDistance >= -1e-5;
                    var currentInside = currentDistance >= -1e-5;
                    if (previousInside != currentInside)
                    {
                        var denominator = previousDistance - currentDistance;
                        if (Math.Abs(denominator) > 1e-12)
                        {
                            var fraction = previousDistance / denominator;
                            output.Add(new Point2f(
                                (float)(previous.X + ((current.X - previous.X) * fraction)),
                                (float)(previous.Y + ((current.Y - previous.Y) * fraction))));
                        }
                    }

                    if (currentInside)
                    {
                        output.Add(current);
                    }

                    previous = current;
                    previousDistance = currentDistance;
                }
            }

            return output.Count < 3 ? 0 : Math.Abs(SignedArea(output));
        }

        private static double SignedArea(IReadOnlyList<Point2f> polygon)
        {
            var area = 0.0;
            for (var index = 0; index < polygon.Count; index++)
            {
                var current = polygon[index];
                var next = polygon[(index + 1) % polygon.Count];
                area += (current.X * next.Y) - (next.X * current.Y);
            }

            return area / 2.0;
        }

        private static double Cross(Point2f start, Point2f end, Point2f point)
        {
            return ((end.X - start.X) * (point.Y - start.Y)) -
                ((end.Y - start.Y) * (point.X - start.X));
        }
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
