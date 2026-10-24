using FluentAssertions;
using IdleAutoGame.Application.Pipeline;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Games.TapTitans2;
using IdleAutoGame.Games.TapTitans2.Detection;
using SkiaSharp;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Games;

/// <summary>
/// Validates complete independence from game and system languages.
/// Ensures all perception, decision, and verification logic functions identically
/// across Latin, Cyrillic, CJK, and Arabic scripts without any text dependency.
/// </summary>
public class LanguageIndependenceTests
{
    [Theory]
    [InlineData("POTENZIA", "it-IT (Latin)")]
    [InlineData("UPGRADE", "en-US (Latin)")]
    [InlineData("УЛУЧШИТЬ", "ru-RU (Cyrillic)")]
    [InlineData("強化", "ja-JP (CJK)")]
    [InlineData("ترقية", "ar-SA (Arabic)")]
    [InlineData("", "Icon/No-text")]
    public void GoldUpgradeButton_IdentifiedByColorAndGeometry_IndependentOfRenderedText(string labelText, string script)
    {
        var detector = new TapTitans2ScreenDetector();

        // Create a synthetic frame with the upgrade drawer open
        int w = 240;
        int h = 480;
        using var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(25, 25, 25));

            // Drawer stone gray panel
            using var drawerPaint = new SKPaint { Color = new SKColor(75, 75, 70) };
            canvas.DrawRect(new SKRect(0, h * 0.55f, w, h * 0.92f), drawerPaint);

            // Gold upgrade button with text overlay rendered in different languages/scripts
            using var goldPaint = new SKPaint { Color = new SKColor(225, 175, 35) };
            var btnRect = new SKRect(w * 0.76f, h * 0.65f, w * 0.94f, h * 0.72f);
            canvas.DrawRect(btnRect, goldPaint);

            if (!string.IsNullOrEmpty(labelText))
            {
                using var textPaint = new SKPaint
                {
                    Color = SKColors.Black,
                    TextSize = 12,
                    IsAntialias = true,
                    TextAlign = SKTextAlign.Center
                };
                canvas.DrawText(labelText, btnRect.MidX, btnRect.MidY + 4, textPaint);
            }

            canvas.Flush();
        }

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsDrawerOpen.Should().BeTrue($"Drawer must be detected in {script}");
        analysis.GoldUpgradeButtons.Should().HaveCount(1, $"Button with '{labelText}' in {script} must be detected purely by color");
        analysis.GoldUpgradeButtons[0].X.Should().BeInRange(0.75, 0.95);
        analysis.GoldUpgradeButtons[0].Y.Should().BeInRange(0.55, 0.92);
    }

    [Fact]
    public void BasePrompt_ContainsNoLanguageSpecificMandates()
    {
        var game = new TapTitans2Definition();
        var basePrompt = game.BasePrompt;

        // Base prompt must instruct model to locate elements VISUALLY and not assume specific text
        basePrompt.Should().Contain("VISUAL INTERPRETATION");
        basePrompt.Should().Contain("vibrant gold/yellow gradient");
        basePrompt.Should().NotContain("look for the word 'Upgrade'");
        basePrompt.Should().NotContain("cerca la parola 'Potenzia'");
    }

    [Fact]
    public void VisualDifferenceDetector_MeasuresPixelDifferences_IndependentOfLanguage()
    {
        int w = 64;
        int h = 64;
        using var bmpBefore = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bmpAfter = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);

        using (var canvas1 = new SKCanvas(bmpBefore))
        {
            canvas1.Clear(new SKColor(40, 40, 40));
        }

        using (var canvas2 = new SKCanvas(bmpAfter))
        {
            canvas2.Clear(new SKColor(80, 80, 80)); // Visual change after upgrade
        }

        var diff = VisualDifferenceDetector.ComputeDifference(bmpBefore, bmpAfter);
        diff.Should().BeGreaterThan(5.0, "Visual difference must quantify graphical change without any language dependency");
    }
}

