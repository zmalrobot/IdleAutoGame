using IdleAutoGame.Core.Models;
using SkiaSharp;

namespace IdleAutoGame.Application.Pipeline;

/// <summary>
/// Fast visual difference detector using SkiaSharp.
/// Compares consecutive screenshot frames to measure visual change percentage,
/// detecting ineffective clicks, frozen screens, and layout changes in under 15ms.
/// </summary>
public static class VisualDifferenceDetector
{
    private const int ComparisonDimension = 64;

    /// <summary>
    /// Computes the visual difference percentage [0.0 - 100.0] between two screenshots.
    /// Returns 0.0 if frames are identical or if either frame is null/empty.
    /// </summary>
    /// <param name="before">The screenshot captured before action execution.</param>
    /// <param name="after">The screenshot captured after action execution.</param>
    /// <param name="roi">Optional normalized region of interest to focus comparison on.</param>
    /// <returns>Percentage difference from 0.0 (identical) to 100.0 (completely different).</returns>
    public static double ComputeDifferencePercentage(ScreenshotData? before, ScreenshotData? after, NormalizedRect? roi = null)
    {
        if (before == null || after == null ||
            before.ImageBytes == null || after.ImageBytes == null ||
            before.ImageBytes.Length == 0 || after.ImageBytes.Length == 0)
        {
            return 0.0;
        }

        try
        {
            using var bmpBefore = SKBitmap.Decode(before.ImageBytes);
            using var bmpAfter = SKBitmap.Decode(after.ImageBytes);

            if (bmpBefore == null || bmpAfter == null)
            {
                return 0.0;
            }

            return ComputeDifference(bmpBefore, bmpAfter, roi);
        }
        catch
        {
            return 0.0;
        }
    }

    /// <summary>
    /// Computes visual difference percentage between two <see cref="SKBitmap"/> instances.
    /// </summary>
    public static double ComputeDifference(SKBitmap bmpBefore, SKBitmap bmpAfter, NormalizedRect? roi = null)
    {
        ArgumentNullException.ThrowIfNull(bmpBefore);
        ArgumentNullException.ThrowIfNull(bmpAfter);

        using var srcBefore = CropRoiIfSpecified(bmpBefore, roi);
        using var srcAfter = CropRoiIfSpecified(bmpAfter, roi);

        var targetInfo = new SKImageInfo(ComparisonDimension, ComparisonDimension, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var thumbBefore = srcBefore.Resize(targetInfo, SKFilterQuality.Low);
        using var thumbAfter = srcAfter.Resize(targetInfo, SKFilterQuality.Low);

        if (thumbBefore == null || thumbAfter == null)
        {
            return 0.0;
        }

        var pixelsBefore = thumbBefore.GetPixelSpan();
        var pixelsAfter = thumbAfter.GetPixelSpan();

        if (pixelsBefore.Length != pixelsAfter.Length || pixelsBefore.Length == 0)
        {
            return 0.0;
        }

        long totalDelta = 0;
        int pixelCount = pixelsBefore.Length / 4;

        for (int i = 0; i < pixelsBefore.Length; i += 4)
        {
            int deltaB = Math.Abs(pixelsBefore[i] - pixelsAfter[i]);
            int deltaG = Math.Abs(pixelsBefore[i + 1] - pixelsAfter[i + 1]);
            int deltaR = Math.Abs(pixelsBefore[i + 2] - pixelsAfter[i + 2]);

            totalDelta += deltaR + deltaG + deltaB;
        }

        // Maximum possible delta: pixelCount * 3 * 255
        double maxDelta = pixelCount * 3.0 * 255.0;
        return (totalDelta / maxDelta) * 100.0;
    }

    private static SKBitmap CropRoiIfSpecified(SKBitmap source, NormalizedRect? roi)
    {
        if (!roi.HasValue)
        {
            // Return a view/clone of the source
            return source;
        }

        var r = roi.Value;
        int cropX = Math.Clamp((int)Math.Round(r.X * source.Width), 0, source.Width - 1);
        int cropY = Math.Clamp((int)Math.Round(r.Y * source.Height), 0, source.Height - 1);
        int cropW = Math.Clamp((int)Math.Round(r.Width * source.Width), 1, source.Width - cropX);
        int cropH = Math.Clamp((int)Math.Round(r.Height * source.Height), 1, source.Height - cropY);

        var subset = new SKBitmap();
        if (source.ExtractSubset(subset, new SKRectI(cropX, cropY, cropX + cropW, cropY + cropH)))
        {
            return subset;
        }

        subset.Dispose();
        return source;
    }
}
