using FluentAssertions;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Games.TapTitans2;
using IdleAutoGame.Games.TapTitans2.Detection;
using SkiaSharp;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Games;

public sealed class ModalAndWindowHandlingTests
{
    [Fact]
    public void Detector_IdentifiesBrightStage24Arena_AsNormalCombat()
    {
        var detector = new TapTitans2ScreenDetector();

        // Measured live on Redmi Note 9 Pro at Stage 24 (snowy mountain daytime biome):
        // Clean arena with sky: R=147, G=190, B=182; Ground: R=51, G=46, B=39
        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(147, 190, 182),
            drawerColor: new SKColor(51, 46, 39));

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsQuitConfirmationDialog.Should().BeFalse("bright Stage 24 arena is clean combat, not quit dialog");
        analysis.IsUnknownOrModal.Should().BeFalse("bright daytime arena biomes must not be misidentified as modal dialogs");
        analysis.IsDrawerOpen.Should().BeFalse("dark ground indicates closed upgrade drawer");
    }

    [Fact]
    public void Detector_IdentifiesQuitConfirmationDialog_FromOrangeAndCyanButtons()
    {
        var detector = new TapTitans2ScreenDetector();

        using var bmp = CreateSyntheticQuitDialog();
        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsQuitConfirmationDialog.Should().BeTrue("orange 'No' button and cyan 'Yes' button match Quit Game popup signature");
        analysis.IsDrawerOpen.Should().BeFalse();
    }

    [Fact]
    public void Detector_IdentifiesOpenDrawer_FromPhysicalDeviceMeasurements()
    {
        var detector = new TapTitans2ScreenDetector();

        // Measured live on Redmi Note 9 Pro with upgrade drawer open:
        // Arena: R=72, G=81, B=83; Drawer body stone-gray: R=74.8, G=79.2, B=81.4
        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(72, 81, 83),
            drawerColor: new SKColor(75, 78, 80));

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsQuitConfirmationDialog.Should().BeFalse();
        analysis.IsUnknownOrModal.Should().BeFalse();
        analysis.IsDrawerOpen.Should().BeTrue("drawer body stone gray matches live open drawer measurement (R~75)");
    }

    [Fact]
    public void Detector_IdentifiesClosedDrawerCombatArena_FromPhysicalDeviceMeasurements()
    {
        var detector = new TapTitans2ScreenDetector();

        // Measured live on Redmi Note 9 Pro with upgrade drawer CLOSED:
        // Arena dark: R=72, G=82, B=84; Drawer body ground dark: R=26.3, G=23.5, B=20.3
        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(72, 82, 84),
            drawerColor: new SKColor(26, 24, 20));

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsQuitConfirmationDialog.Should().BeFalse();
        analysis.IsUnknownOrModal.Should().BeFalse();
        analysis.IsDrawerOpen.Should().BeFalse("dark arena combat ground (R~26) must not trigger drawer open");
    }

    [Fact]
    public void Strategy_WhenQuitConfirmationDialogDetected_TapsOrangeNoButtonWithoutBackKey()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        using var bmp = CreateSyntheticQuitDialog();
        var screenshot = CreateScreenshotData(bmp);

        var result = strategy.EvaluateFrame(screenshot, sessionState);

        result.ShouldYieldToSupervisor.Should().BeFalse();
        result.Action.Should().NotBeNull();
        result.Action!.Action.Should().Be(ActionType.Tap);
        result.Action.Action.Should().NotBe(ActionType.Back, "Sending Back opens Quit Game dialog; popup must be dismissed via 'No' button tap");
        result.Action.Parameters.X.Should().Be(0.295);
        result.Action.Parameters.Y.Should().Be(0.656);
        result.Action.Parameters.Target.Should().Be("DismissQuitDialogNoButton");
        result.StateAssessment.Should().Be(GameStateAssessment.Dialog);
    }

    [Fact]
    public void Strategy_WhenDrawerFinishes_ClosesDrawerViaTabRetapWithoutBackKey()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(72, 81, 83),
            drawerColor: new SKColor(75, 78, 80));
        var screenshot = CreateScreenshotData(bmp);

        // 1. First frame in empty drawer: Switches to Tab 1 (Heroes)
        var res1 = strategy.EvaluateFrame(screenshot, sessionState);
        res1.Action!.Action.Should().Be(ActionType.Tap);
        res1.Action.Parameters.Target.Should().Be("HeroesTab");

        // 2. Second frame in empty drawer: All tabs checked -> Re-taps active Tab 1 (Heroes) at Y=0.95 to close drawer
        var res2 = strategy.EvaluateFrame(screenshot, sessionState);
        res2.Action!.Action.Should().Be(ActionType.Tap);
        res2.Action.Action.Should().NotBe(ActionType.Back, "Back key triggers Quit Game dialog in Tap Titans 2");
        res2.Action.Parameters!.Target.Should().Be("HeroesTab");
        res2.Action.Parameters.Y.Should().Be(0.95);
        res2.Action.Explanation.Should().Contain("Close drawer by re-tapping active HeroesTab");
        res2.StateAssessment.Should().Be(GameStateAssessment.Menu);
    }

    [Fact]
    public void Strategy_WhenUnknownOverlayDetected_YieldsToVlmSupervisorWithoutBackKey()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(80, 80, 80),
            drawerColor: new SKColor(160, 160, 160));
        var screenshot = CreateScreenshotData(bmp);

        var result = strategy.EvaluateFrame(screenshot, sessionState);

        result.ShouldYieldToSupervisor.Should().BeTrue();
        result.Reason.Should().Contain("Yielding to VLM supervisor on GPU");
        result.StateAssessment.Should().Be(GameStateAssessment.Dialog);
        result.Action.Should().BeNull();
    }

    [Fact]
    public void Strategy_NeverExecutesCombatMultiTap_WhenDrawerOrQuitDialogIsOpen()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        // Drawer open
        using var drawerBmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(70, 80, 80),
            drawerColor: new SKColor(75, 75, 75));
        var drawerScreenshot = CreateScreenshotData(drawerBmp);

        var drawerResult = strategy.EvaluateFrame(drawerScreenshot, sessionState);
        drawerResult.Action?.Action.Should().NotBe(ActionType.MultiTap);

        // Quit dialog open
        using var quitBmp = CreateSyntheticQuitDialog();
        var quitScreenshot = CreateScreenshotData(quitBmp);

        var quitResult = strategy.EvaluateFrame(quitScreenshot, sessionState);
        quitResult.Action?.Action.Should().NotBe(ActionType.MultiTap);
        quitResult.Action?.Action.Should().Be(ActionType.Tap);
        quitResult.Action?.Parameters.Target.Should().Be("DismissQuitDialogNoButton");
    }

    private static SKBitmap CreateSyntheticDeviceFrame(SKColor arenaColor, SKColor drawerColor)
    {
        int w = 270;
        int h = 600;
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(new SKColor(20, 20, 20));

        // Arena region: Y in [0.18 .. 0.55]
        using var arenaPaint = new SKPaint { Color = arenaColor };
        canvas.DrawRect(new SKRect(w * 0.10f, h * 0.18f, w * 0.90f, h * 0.55f), arenaPaint);

        // Drawer region: Y in [0.55 .. 0.92]
        using var drawerPaint = new SKPaint { Color = drawerColor };
        canvas.DrawRect(new SKRect(0, h * 0.55f, w, h * 0.92f), drawerPaint);

        canvas.Flush();
        return bmp;
    }

    private static SKBitmap CreateSyntheticQuitDialog()
    {
        int w = 270;
        int h = 600;
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(new SKColor(40, 40, 40));

        // Orange No button: X in [0.12..0.48], Y in [0.63..0.68]
        using var orangePaint = new SKPaint { Color = new SKColor(220, 130, 30) };
        canvas.DrawRect(new SKRect(w * 0.15f, h * 0.635f, w * 0.45f, h * 0.675f), orangePaint);

        // Cyan Yes button: X in [0.53..0.88], Y in [0.63..0.68]
        using var cyanPaint = new SKPaint { Color = new SKColor(30, 180, 220) };
        canvas.DrawRect(new SKRect(w * 0.55f, h * 0.635f, w * 0.85f, h * 0.675f), cyanPaint);

        canvas.Flush();
        return bmp;
    }

    private static ScreenshotData CreateScreenshotData(SKBitmap bmp)
    {
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new ScreenshotData
        {
            ImageBytes = data.ToArray(),
            Width = bmp.Width,
            Height = bmp.Height,
            CycleNumber = 1
        };
    }
}
