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
    public void Detector_IdentifiesArenaModalDialog_FromPhysicalDeviceMeasurements()
    {
        var detector = new TapTitans2ScreenDetector();

        // Measured live on Redmi Note 9 Pro:
        // Modal open over arena: R=154.9, G=185.0, B=174.3
        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(155, 185, 175),
            drawerColor: new SKColor(50, 47, 38));

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsUnknownOrModal.Should().BeTrue("arena brightness and chromaticity indicate a dialog/modal window");
        analysis.IsDrawerOpen.Should().BeFalse("a modal over the arena takes precedence over the drawer");
    }

    [Fact]
    public void Detector_IdentifiesOpenDrawer_FromPhysicalDeviceMeasurements()
    {
        var detector = new TapTitans2ScreenDetector();

        // Measured live on Redmi Note 9 Pro with upgrade drawer open:
        // Arena dark: R=72, G=81, B=83; Drawer body stone-gray: R=74.8, G=79.2, B=81.4
        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(72, 81, 83),
            drawerColor: new SKColor(75, 78, 80));

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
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
        analysis.IsUnknownOrModal.Should().BeFalse();
        analysis.IsDrawerOpen.Should().BeFalse("dark arena combat ground (R~26) must not trigger drawer open");
    }

    [Fact]
    public void Strategy_WhenDrawerFinishes_ResumesCombatWithoutBackKey()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(72, 81, 83),
            drawerColor: new SKColor(75, 78, 80));
        var screenshot = CreateScreenshotData(bmp);

        // 1. First frame in empty drawer: Switches to Tab 1
        var res1 = strategy.EvaluateFrame(screenshot, sessionState);
        res1.Action!.Action.Should().Be(ActionType.Tap);
        res1.Action.Parameters.Target.Should().Be("HeroesTab");

        // 2. Second frame in empty drawer: All tabs checked -> Resumes arena combat taps, NEVER emits Back
        var res2 = strategy.EvaluateFrame(screenshot, sessionState);
        res2.Action!.Action.Should().Be(ActionType.MultiTap);
        res2.Action.Action.Should().NotBe(ActionType.Back, "Back key triggers Quit Game dialog in Tap Titans 2");
        res2.Action.Parameters!.Target.Should().Be("CombatTitanArena");
    }

    [Fact]
    public void Strategy_WhenModalDetected_FirstAttemptsBackDismissal()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(155, 185, 175),
            drawerColor: new SKColor(50, 47, 38));
        var screenshot = CreateScreenshotData(bmp);

        var result = strategy.EvaluateFrame(screenshot, sessionState);

        result.ShouldYieldToSupervisor.Should().BeFalse();
        result.Action.Should().NotBeNull();
        result.Action!.Action.Should().Be(ActionType.Back);
        result.StateAssessment.Should().Be(GameStateAssessment.Dialog);
        result.Action.Explanation.Should().Contain("Android Back");
    }

    [Fact]
    public void Strategy_WhenModalPersistsAfterBack_YieldsToVlmSupervisor()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        using var bmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(155, 185, 175),
            drawerColor: new SKColor(50, 47, 38));
        var screenshot = CreateScreenshotData(bmp);

        // First attempt emits Back
        var firstResult = strategy.EvaluateFrame(screenshot, sessionState);
        firstResult.Action!.Action.Should().Be(ActionType.Back);

        // Second attempt on persisting modal yields to VLM on GPU
        var secondResult = strategy.EvaluateFrame(screenshot, sessionState);
        secondResult.ShouldYieldToSupervisor.Should().BeTrue();
        secondResult.Reason.Should().Contain("persisted after Back dismiss attempt");
        secondResult.StateAssessment.Should().Be(GameStateAssessment.Dialog);
    }

    [Fact]
    public void Strategy_WhenModalClosesAfterBack_ResumesNormalGameLoop()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();

        // 1. Frame with Modal
        using var modalBmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(155, 185, 175),
            drawerColor: new SKColor(50, 47, 38));
        var modalScreenshot = CreateScreenshotData(modalBmp);

        var res1 = strategy.EvaluateFrame(modalScreenshot, sessionState);
        res1.Action!.Action.Should().Be(ActionType.Back);

        // 2. Next frame: Modal has closed, clean combat arena
        using var cleanBmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(70, 80, 80),
            drawerColor: new SKColor(25, 25, 20));
        var cleanScreenshot = CreateScreenshotData(cleanBmp);

        var res2 = strategy.EvaluateFrame(cleanScreenshot, sessionState);
        res2.ShouldYieldToSupervisor.Should().BeFalse();
        res2.Action.Should().NotBeNull();
        res2.Action!.Action.Should().Be(ActionType.MultiTap);
        res2.Action.Parameters!.Target.Should().Be("CombatTitanArena");
    }

    [Fact]
    public void Strategy_NeverExecutesCombatMultiTap_WhenDrawerOrModalIsOpen()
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

        // Modal open
        using var modalBmp = CreateSyntheticDeviceFrame(
            arenaColor: new SKColor(160, 190, 180),
            drawerColor: new SKColor(30, 30, 30));
        var modalScreenshot = CreateScreenshotData(modalBmp);

        var modalResult = strategy.EvaluateFrame(modalScreenshot, sessionState);
        modalResult.Action?.Action.Should().NotBe(ActionType.MultiTap);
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

