using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace TextualImage.Core;

public sealed record PpOcrDetection(Point2f[] Points, float Score);

public sealed class PpOcrTextDetector : IDisposable
{
    public const int DefaultLimitSideLength = 736;
    private const int MaximumSideLength = 4000;
    private const int ResizeAlignment = 32;
    private const long MaximumInputElements = 48_000_000;

    private const float MeanBlue = 0.485f;
    private const float MeanGreen = 0.456f;
    private const float MeanRed = 0.406f;
    private const float StdBlue = 0.229f;
    private const float StdGreen = 0.224f;
    private const float StdRed = 0.225f;

    private readonly InferenceSession session;
    private readonly string inputName;
    private readonly float threshold;
    private readonly float boxThreshold;
    private readonly int maxCandidates;
    private readonly float unclipRatio;

    public PpOcrTextDetector(
        string modelPath,
        float threshold = 0.2f,
        float boxThreshold = 0.45f,
        int maxCandidates = 3000,
        float unclipRatio = 1.4f,
        int intraOpThreads = 4)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ValidatePostProcessOptions(threshold, boxThreshold, maxCandidates, unclipRatio);
        if (intraOpThreads < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(intraOpThreads));
        }

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("The pinned detection model was not found.", modelPath);
        }

        this.threshold = threshold;
        this.boxThreshold = boxThreshold;
        this.maxCandidates = maxCandidates;
        this.unclipRatio = unclipRatio;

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
            throw new InvalidDataException("The pinned PP-OCRv6 detector must have exactly one input and one output.");
        }

        var input = session.InputMetadata.Single();
        if (input.Value.ElementType != typeof(float) ||
            input.Value.Dimensions.Length != 4 ||
            (input.Value.Dimensions[0] > 0 && input.Value.Dimensions[0] != 1) ||
            input.Value.Dimensions[1] != 3 ||
            input.Value.Dimensions[2] == 0 ||
            input.Value.Dimensions[3] == 0)
        {
            var actualShape = string.Join("x", input.Value.Dimensions);
            session.Dispose();
            throw new InvalidDataException($"The pinned PP-OCRv6 detector input must be a float NCHW tensor with 3 channels; actual input is {input.Value.ElementType} [{actualShape}].");
        }

        var output = session.OutputMetadata.Single().Value;
        if (output.ElementType != typeof(float) ||
            output.Dimensions.Length != 4 ||
            (output.Dimensions[0] > 0 && output.Dimensions[0] != 1) ||
            output.Dimensions[1] != 1 ||
            output.Dimensions[2] == 0 ||
            output.Dimensions[3] == 0)
        {
            var actualShape = string.Join("x", output.Dimensions);
            session.Dispose();
            throw new InvalidDataException($"The pinned PP-OCRv6 detector output must be a float [1,1,H,W] map; actual output is {output.ElementType} [{actualShape}].");
        }

        inputName = input.Key;
    }

    public IReadOnlyList<PpOcrDetection> Detect(Mat image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Empty() || image.Type() != MatType.CV_8UC3)
        {
            throw new ArgumentException("The detector expects a non-empty 8-bit BGR image.", nameof(image));
        }

        var (resizedWidth, resizedHeight) = GetTestResizeDimensions(image.Width, image.Height);
        var elementCount = checked(3L * resizedWidth * resizedHeight);
        if (elementCount > MaximumInputElements)
        {
            throw new ArgumentOutOfRangeException(nameof(image), "The resized detector input exceeds the bounded tensor size.");
        }
        using var resized = new Mat();
        Cv2.Resize(image, resized, new Size(resizedWidth, resizedHeight), 0, 0, InterpolationFlags.Linear);
        var inputValues = PrepareInput(resized);
        var tensor = new DenseTensor<float>(inputValues, new[] { 1, 3, resizedHeight, resizedWidth });
        var input = NamedOnnxValue.CreateFromTensor(inputName, tensor);
        using var outputs = session.Run(new[] { input });
        if (outputs.Count != 1)
        {
            throw new InvalidDataException("The detector returned an unexpected number of output tensors.");
        }

        var output = outputs.Single().AsTensor<float>();
        if (output.Dimensions.Length != 4 ||
            output.Dimensions[0] != 1 ||
            output.Dimensions[1] != 1 ||
            output.Dimensions[2] < 1 ||
            output.Dimensions[3] < 1)
        {
            throw new InvalidDataException("The detector returned an output tensor with an unexpected shape.");
        }

        var scores = ((IEnumerable<float>)output).ToArray();
        if (scores.Any(score => !float.IsFinite(score) || score < 0 || score > 1))
        {
            throw new InvalidDataException("The detector returned a non-finite or out-of-range probability map.");
        }

        var mapHeight = output.Dimensions[2];
        var mapWidth = output.Dimensions[3];
        var boxes = DecodeScoreMap(scores, mapWidth, mapHeight, threshold, boxThreshold, maxCandidates, unclipRatio);
        var scaleX = resizedWidth / (double)image.Width;
        var scaleY = resizedHeight / (double)image.Height;
        return boxes
            .Select(box => new PpOcrDetection(
                box.Points.Select(point => new Point2f(
                    (float)Math.Clamp(point.X * resizedWidth / mapWidth / scaleX, 0, image.Width - 1),
                    (float)Math.Clamp(point.Y * resizedHeight / mapHeight / scaleY, 0, image.Height - 1))).ToArray(),
                box.Score))
            .ToArray();
    }

    public static IReadOnlyList<PpOcrDetection> DecodeScoreMap(
        IReadOnlyList<float> scores,
        int width,
        int height,
        float threshold = 0.2f,
        float boxThreshold = 0.45f,
        int maxCandidates = 3000,
        float unclipRatio = 1.4f)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ValidatePostProcessOptions(threshold, boxThreshold, maxCandidates, unclipRatio);
        if (width < 1 || height < 1 || scores.Count != checked(width * height))
        {
            throw new ArgumentException("The probability map dimensions do not match its values.", nameof(scores));
        }

        if (scores.Any(score => !float.IsFinite(score) || score < 0 || score > 1))
        {
            throw new ArgumentException("The probability map must contain only finite values from zero to one.", nameof(scores));
        }

        var binaryPixels = new byte[scores.Count];
        for (var index = 0; index < scores.Count; index++)
        {
            binaryPixels[index] = scores[index] > threshold ? (byte)255 : (byte)0;
        }

        using var binary = new Mat(height, width, MatType.CV_8UC1);
        Marshal.Copy(binaryPixels, 0, binary.Data, binaryPixels.Length);
        Cv2.FindContours(
            binary,
            out Point[][] contours,
            out _,
            RetrievalModes.List,
            ContourApproximationModes.ApproxSimple);

        var detections = new List<PpOcrDetection>();
        foreach (var contour in contours.Take(maxCandidates))
        {
            var rectangle = Cv2.MinAreaRect(contour);
            var points = OrderRectanglePoints(rectangle.Points());
            if (MinimumSideLength(points) < 3)
            {
                continue;
            }

            var score = FastBoxScore(scores, width, height, points);
            if (score < boxThreshold)
            {
                continue;
            }

            var area = PolygonArea(points);
            var perimeter = PolygonPerimeter(points);
            if (area <= 0 || perimeter <= 0)
            {
                continue;
            }

            var distance = area * unclipRatio / perimeter;
            var expanded = ExpandConvexQuadrilateral(points, distance);
            if (MinimumSideLength(expanded) < 5)
            {
                continue;
            }

            detections.Add(new PpOcrDetection(expanded, score));
        }

        return detections;
    }

    public void Dispose()
    {
        session.Dispose();
    }

    private static float[] PrepareInput(Mat image)
    {
        var elementCount = checked(3L * image.Width * image.Height);
        if (elementCount > MaximumInputElements)
        {
            throw new ArgumentOutOfRangeException(nameof(image), "The resized detector input exceeds the bounded tensor size.");
        }

        var values = new float[(int)elementCount];
        var planeSize = image.Width * image.Height;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var pixel = image.At<Vec3b>(y, x);
                var offset = (y * image.Width) + x;
                values[offset] = Normalize(pixel.Item0, MeanBlue, StdBlue);
                values[planeSize + offset] = Normalize(pixel.Item1, MeanGreen, StdGreen);
                values[(2 * planeSize) + offset] = Normalize(pixel.Item2, MeanRed, StdRed);
            }
        }

        return values;
    }

    private static (int Width, int Height) GetTestResizeDimensions(int width, int height)
    {
        var scale = Math.Min(width, height) < DefaultLimitSideLength
            ? DefaultLimitSideLength / (double)Math.Min(width, height)
            : 1.0;
        var resizedWidth = (int)(width * scale);
        var resizedHeight = (int)(height * scale);
        if (Math.Max(resizedWidth, resizedHeight) > MaximumSideLength)
        {
            var maximumScale = MaximumSideLength / (double)Math.Max(resizedWidth, resizedHeight);
            resizedWidth = (int)(resizedWidth * maximumScale);
            resizedHeight = (int)(resizedHeight * maximumScale);
        }

        resizedWidth = Math.Max((int)Math.Round(resizedWidth / (double)ResizeAlignment, MidpointRounding.ToEven) * ResizeAlignment, ResizeAlignment);
        resizedHeight = Math.Max((int)Math.Round(resizedHeight / (double)ResizeAlignment, MidpointRounding.ToEven) * ResizeAlignment, ResizeAlignment);
        return (resizedWidth, resizedHeight);
    }

    private static float Normalize(byte value, float mean, float standardDeviation)
    {
        return ((value / 255.0f) - mean) / standardDeviation;
    }

    private static float FastBoxScore(
        IReadOnlyList<float> scores,
        int width,
        int height,
        IReadOnlyList<Point2f> points)
    {
        var left = Math.Clamp((int)Math.Floor(points.Min(point => point.X)), 0, width - 1);
        var right = Math.Clamp((int)Math.Ceiling(points.Max(point => point.X)), 0, width - 1);
        var top = Math.Clamp((int)Math.Floor(points.Min(point => point.Y)), 0, height - 1);
        var bottom = Math.Clamp((int)Math.Ceiling(points.Max(point => point.Y)), 0, height - 1);
        if (left > right || top > bottom)
        {
            return 0;
        }

        using var mask = new Mat(bottom - top + 1, right - left + 1, MatType.CV_8UC1, Scalar.All(0));
        var localPoints = points
            .Select(point => new Point((int)(point.X - left), (int)(point.Y - top)))
            .ToArray();
        Cv2.FillPoly(mask, new[] { localPoints }, Scalar.All(1));

        var scoreSum = 0.0;
        var selectedCount = 0;
        for (var y = 0; y < mask.Rows; y++)
        {
            for (var x = 0; x < mask.Cols; x++)
            {
                if (mask.At<byte>(y, x) == 0)
                {
                    continue;
                }

                scoreSum += scores[((y + top) * width) + x + left];
                selectedCount++;
            }
        }

        return selectedCount == 0 ? 0 : (float)(scoreSum / selectedCount);
    }

    private static Point2f[] OrderRectanglePoints(Point2f[] points)
    {
        var sorted = points.OrderBy(point => point.X).ToArray();
        if (sorted.Length != 4)
        {
            throw new InvalidDataException("The detector could not form a four-point text box.");
        }

        var first = sorted[1].Y > sorted[0].Y ? 0 : 1;
        var fourth = first == 0 ? 1 : 0;
        var second = sorted[3].Y > sorted[2].Y ? 2 : 3;
        var third = second == 2 ? 3 : 2;
        return new[] { sorted[first], sorted[second], sorted[third], sorted[fourth] };
    }

    private static Point2f[] ExpandConvexQuadrilateral(IReadOnlyList<Point2f> points, double distance)
    {
        var orientation = SignedPolygonArea(points) >= 0 ? 1.0 : -1.0;
        var expanded = new Point2f[points.Count];
        for (var index = 0; index < points.Count; index++)
        {
            var previousIndex = (index + points.Count - 1) % points.Count;
            var nextIndex = (index + 1) % points.Count;
            var previousStart = points[previousIndex];
            var current = points[index];
            var next = points[nextIndex];
            var previousDirection = Subtract(current, previousStart);
            var currentDirection = Subtract(next, current);
            var previousNormal = OutwardNormal(previousDirection, orientation);
            var currentNormal = OutwardNormal(currentDirection, orientation);
            var previousOffset = Add(current, Multiply(previousNormal, distance));
            var currentOffset = Add(current, Multiply(currentNormal, distance));
            expanded[index] = IntersectLines(previousOffset, previousDirection, currentOffset, currentDirection);
        }

        return expanded;
    }

    private static Point2f OutwardNormal(Point2f direction, double orientation)
    {
        var length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
        if (length <= 0)
        {
            throw new InvalidDataException("A detector box has a zero-length edge.");
        }

        return new Point2f(
            (float)(orientation * direction.Y / length),
            (float)(orientation * -direction.X / length));
    }

    private static Point2f IntersectLines(
        Point2f firstOrigin,
        Point2f firstDirection,
        Point2f secondOrigin,
        Point2f secondDirection)
    {
        var denominator = Cross(firstDirection, secondDirection);
        if (Math.Abs(denominator) < 1e-9)
        {
            throw new InvalidDataException("The detector could not expand a degenerate text box.");
        }

        var originDifference = Subtract(secondOrigin, firstOrigin);
        var scale = Cross(originDifference, secondDirection) / denominator;
        return Add(firstOrigin, Multiply(firstDirection, scale));
    }

    private static double MinimumSideLength(IReadOnlyList<Point2f> points)
    {
        var minimum = double.PositiveInfinity;
        for (var index = 0; index < points.Count; index++)
        {
            var next = points[(index + 1) % points.Count];
            minimum = Math.Min(minimum, Distance(points[index], next));
        }

        return minimum;
    }

    private static double PolygonArea(IReadOnlyList<Point2f> points) => Math.Abs(SignedPolygonArea(points));

    private static double SignedPolygonArea(IReadOnlyList<Point2f> points)
    {
        var area = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            var current = points[index];
            var next = points[(index + 1) % points.Count];
            area += (current.X * next.Y) - (next.X * current.Y);
        }

        return area / 2.0;
    }

    private static double PolygonPerimeter(IReadOnlyList<Point2f> points)
    {
        var perimeter = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            perimeter += Distance(points[index], points[(index + 1) % points.Count]);
        }

        return perimeter;
    }

    private static double Distance(Point2f first, Point2f second)
    {
        var x = first.X - second.X;
        var y = first.Y - second.Y;
        return Math.Sqrt((x * x) + (y * y));
    }

    private static Point2f Subtract(Point2f first, Point2f second) => new(first.X - second.X, first.Y - second.Y);

    private static Point2f Add(Point2f first, Point2f second) => new(first.X + second.X, first.Y + second.Y);

    private static Point2f Multiply(Point2f point, double scalar) => new((float)(point.X * scalar), (float)(point.Y * scalar));

    private static double Cross(Point2f first, Point2f second) => (first.X * second.Y) - (first.Y * second.X);

    private static void ValidatePostProcessOptions(float threshold, float boxThreshold, int maxCandidates, float unclipRatio)
    {
        if (!float.IsFinite(threshold) || threshold < 0 || threshold > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(threshold));
        }

        if (!float.IsFinite(boxThreshold) || boxThreshold < 0 || boxThreshold > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(boxThreshold));
        }

        if (maxCandidates < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCandidates));
        }

        if (!float.IsFinite(unclipRatio) || unclipRatio <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unclipRatio));
        }
    }
}
