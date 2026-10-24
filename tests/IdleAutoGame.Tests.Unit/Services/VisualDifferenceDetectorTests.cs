using FluentAssertions;
using IdleAutoGame.Application.Pipeline;
using IdleAutoGame.Core.Models;
using SkiaSharp;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Services;

public class VisualDifferenceDetectorTests
{
    private static byte[] CreateSolidColorPngBytes(int width, int height, SKColor color)
    {
        using var bmp = new SKBitmap(width, height);
        bmp.Erase(color);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void ComputeDifferencePercentage_WhenEitherScreenshotIsNull_ReturnsZero()
    {
        var validBytes = CreateSolidColorPngBytes(64, 64, SKColors.Red);
        var validShot = new ScreenshotData { ImageBytes = validBytes, Width = 64, Height = 64 };

        VisualDifferenceDetector.ComputeDifferencePercentage(null, validShot).Should().Be(0.0);
        VisualDifferenceDetector.ComputeDifferencePercentage(validShot, null).Should().Be(0.0);
    }

    [Fact]
    public void ComputeDifferencePercentage_WhenFramesAreIdentical_ReturnsZero()
    {
        var bytes = CreateSolidColorPngBytes(64, 64, SKColors.Blue);
        var shot1 = new ScreenshotData { ImageBytes = bytes, Width = 64, Height = 64 };
        var shot2 = new ScreenshotData { ImageBytes = bytes, Width = 64, Height = 64 };

        double diff = VisualDifferenceDetector.ComputeDifferencePercentage(shot1, shot2);
        diff.Should().BeApproximately(0.0, 0.001);
    }

    [Fact]
    public void ComputeDifferencePercentage_WhenFramesAreCompletelyInverted_ReturnsOneHundred()
    {
        var blackBytes = CreateSolidColorPngBytes(64, 64, SKColors.Black);
        var whiteBytes = CreateSolidColorPngBytes(64, 64, SKColors.White);

        var shotBlack = new ScreenshotData { ImageBytes = blackBytes, Width = 64, Height = 64 };
        var shotWhite = new ScreenshotData { ImageBytes = whiteBytes, Width = 64, Height = 64 };

        double diff = VisualDifferenceDetector.ComputeDifferencePercentage(shotBlack, shotWhite);
        diff.Should().BeApproximately(100.0, 1.0);
    }

    [Fact]
    public void ComputeDifferencePercentage_WithRoi_FocusesOnTargetArea()
    {
        // Create an image that is white on top half and black on bottom half
        using var bmp1 = new SKBitmap(100, 100);
        bmp1.Erase(SKColors.White);

        using var bmp2 = new SKBitmap(100, 100);
        bmp2.Erase(SKColors.White);

        // Modify only the bottom half of bmp2 to black
        for (int y = 50; y < 100; y++)
        {
            for (int x = 0; x < 100; x++)
            {
                bmp2.SetPixel(x, y, SKColors.Black);
            }
        }

        // ROI on top half: should be 0.0% difference
        var topRoi = new NormalizedRect(0.0, 0.0, 1.0, 0.5);
        double topDiff = VisualDifferenceDetector.ComputeDifference(bmp1, bmp2, topRoi);
        topDiff.Should().BeApproximately(0.0, 1.0);

        // ROI on bottom half: should be ~100.0% difference
        var bottomRoi = new NormalizedRect(0.0, 0.5, 1.0, 0.5);
        double bottomDiff = VisualDifferenceDetector.ComputeDifference(bmp1, bmp2, bottomRoi);
        bottomDiff.Should().BeGreaterThan(90.0);
    }
}

