using FluentAssertions;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Games.TapTitans2;
using IdleAutoGame.Games.TapTitans2.Detection;
using SkiaSharp;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Games;

public class TapTitans2FastLoopTests
{
    [Fact]
    public void TapTitans2Definition_Implements_IFastLoopGameDefinition()
    {
        var game = new TapTitans2Definition();
        game.Should().BeAssignableTo<IFastLoopGameDefinition>();

        var strategy = ((IFastLoopGameDefinition)game).CreateFastLoopStrategy();
        strategy.Should().NotBeNull();
        strategy.Should().BeOfType<TapTitans2FastLoopStrategy>();
    }

    [Fact]
    public void TapTitans2ScreenDetector_NullOrEmpty_ReturnsInvalid()
    {
        var detector = new TapTitans2ScreenDetector();

        var resNull = detector.Analyze((byte[]?)null);
        resNull.IsValid.Should().BeFalse();

        var resEmpty = detector.Analyze(Array.Empty<byte>());
        resEmpty.IsValid.Should().BeFalse();
    }

    [Fact]
    public void TapTitans2ScreenDetector_DetectsCombatArena()
    {
        var detector = new TapTitans2ScreenDetector();
        using var bmp = CreateSyntheticFrame(
            drawerColor: new SKColor(30, 30, 20), // Dark combat ground
            bossButtonColor: new SKColor(20, 20, 20),
            hasGoldButton: false);

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsDrawerOpen.Should().BeFalse();
        analysis.IsBossReady.Should().BeFalse();
        analysis.GoldUpgradeButtons.Should().BeEmpty();
    }

    [Fact]
    public void TapTitans2ScreenDetector_DetectsBossSkullButton()
    {
        var detector = new TapTitans2ScreenDetector();
        using var bmp = CreateSyntheticFrame(
            drawerColor: new SKColor(30, 30, 20),
            bossButtonColor: new SKColor(160, 115, 45), // Orange/gold skull button
            hasGoldButton: false);

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsBossReady.Should().BeTrue();
        analysis.IsDrawerOpen.Should().BeFalse();
    }

    [Fact]
    public void TapTitans2ScreenDetector_DetectsDrawerAndGoldUpgradeButton()
    {
        var detector = new TapTitans2ScreenDetector();
        using var bmp = CreateSyntheticFrame(
            drawerColor: new SKColor(80, 75, 70), // Neutral stone gray drawer
            bossButtonColor: new SKColor(20, 20, 20),
            hasGoldButton: true);

        var analysis = detector.Analyze(bmp);

        analysis.IsValid.Should().BeTrue();
        analysis.IsDrawerOpen.Should().BeTrue();
        analysis.GoldUpgradeButtons.Should().NotBeEmpty();
        analysis.GoldUpgradeButtons[0].X.Should().BeInRange(0.75, 0.95);
        analysis.GoldUpgradeButtons[0].Y.Should().BeInRange(0.55, 0.92);
    }

    [Fact]
    public void TapTitans2FastLoopStrategy_CombatState_ExecutesMultiTap()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();
        using var bmp = CreateSyntheticFrame(new SKColor(30, 30, 20), new SKColor(20, 20, 20), hasGoldButton: false);
        var screenshot = CreateScreenshotData(bmp);

        var result = strategy.EvaluateFrame(screenshot, sessionState);

        result.ShouldYieldToSupervisor.Should().BeFalse();
        result.Action.Should().NotBeNull();
        result.Action!.Action.Should().Be(ActionType.MultiTap);
        result.Action.Parameters.X.Should().Be(0.50);
        result.Action.Parameters.Y.Should().Be(0.42);
        result.StateAssessment.Should().Be(GameStateAssessment.Normal);
    }

    [Fact]
    public void TapTitans2FastLoopStrategy_BossReady_ExecutesBossTap()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();
        using var bmp = CreateSyntheticFrame(new SKColor(30, 30, 20), new SKColor(160, 115, 45), hasGoldButton: false);
        var screenshot = CreateScreenshotData(bmp);

        var result = strategy.EvaluateFrame(screenshot, sessionState);

        result.ShouldYieldToSupervisor.Should().BeFalse();
        result.Action.Should().NotBeNull();
        result.Action!.Action.Should().Be(ActionType.Tap);
        result.Action.Parameters.X.Should().Be(0.89);
        result.Action.Parameters.Y.Should().Be(0.10);
        result.StateAssessment.Should().Be(GameStateAssessment.BossFight);
    }

    [Fact]
    public void TapTitans2FastLoopStrategy_PeriodicUpgradeCheck_OpensSwordMasterTab()
    {
        var strategy = new TapTitans2FastLoopStrategy { CombatBurstsBeforeUpgradeCheck = 3 };
        var sessionState = new SessionState();
        using var bmp = CreateSyntheticFrame(new SKColor(30, 30, 20), new SKColor(20, 20, 20), hasGoldButton: false);
        var screenshot = CreateScreenshotData(bmp);

        // Burst 1
        var r1 = strategy.EvaluateFrame(screenshot, sessionState);
        r1.Action!.Action.Should().Be(ActionType.MultiTap);

        // Burst 2
        var r2 = strategy.EvaluateFrame(screenshot, sessionState);
        r2.Action!.Action.Should().Be(ActionType.MultiTap);

        // Burst 3 (Trigger threshold reached) -> Open Tab 0
        var r3 = strategy.EvaluateFrame(screenshot, sessionState);
        r3.Action!.Action.Should().Be(ActionType.Tap);
        r3.Action.Parameters.X.Should().Be(0.08);
        r3.Action.Parameters.Y.Should().Be(0.93);
        r3.StateAssessment.Should().Be(GameStateAssessment.Menu);
    }

    [Fact]
    public void TapTitans2FastLoopStrategy_DrawerOpenWithGold_BuysUpgrade()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();
        using var bmp = CreateSyntheticFrame(new SKColor(80, 75, 70), new SKColor(20, 20, 20), hasGoldButton: true);
        var screenshot = CreateScreenshotData(bmp);

        var result = strategy.EvaluateFrame(screenshot, sessionState);

        result.ShouldYieldToSupervisor.Should().BeFalse();
        result.Action.Should().NotBeNull();
        result.Action!.Action.Should().Be(ActionType.Tap);
        result.Action.Parameters.Target.Should().Be("GoldUpgradeButton");
        result.StateAssessment.Should().Be(GameStateAssessment.Menu);
    }

    [Fact]
    public void TapTitans2FastLoopStrategy_DrawerOpenNoGold_SwitchesToHeroesThenResumesCombatWithoutBack()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();
        using var bmp = CreateSyntheticFrame(new SKColor(80, 75, 70), new SKColor(20, 20, 20), hasGoldButton: false);
        var screenshot = CreateScreenshotData(bmp);

        // 1st evaluation in empty drawer: Switches to Heroes (Tab 1)
        var res1 = strategy.EvaluateFrame(screenshot, sessionState);
        res1.Action!.Action.Should().Be(ActionType.Tap);
        res1.Action.Parameters.X.Should().Be(0.25);
        res1.Action.Parameters.Y.Should().Be(0.93);
        res1.Action.Parameters.Target.Should().Be("HeroesTab");

        // 2nd evaluation in empty drawer: Resumes combat taps in arena without Back key
        var res2 = strategy.EvaluateFrame(screenshot, sessionState);
        res2.Action!.Action.Should().Be(ActionType.MultiTap);
        res2.Action.Explanation.Should().Contain("Resume combat taps in arena");
        res2.StateAssessment.Should().Be(GameStateAssessment.Normal);
    }

    [Fact]
    public void TapTitans2FastLoopStrategy_ModalDialog_FirstAttemptsBack_ThenYieldsToSupervisor()
    {
        var strategy = new TapTitans2FastLoopStrategy();
        var sessionState = new SessionState();
        // Abnormally bright background with drawer closed indicates dialog / tournament popup
        using var bmp = CreateSyntheticFrame(new SKColor(140, 140, 140), new SKColor(20, 20, 20), hasGoldButton: false);
        var screenshot = CreateScreenshotData(bmp);

        // 1st attempt: emits Back to dismiss modal
        var res1 = strategy.EvaluateFrame(screenshot, sessionState);
        res1.ShouldYieldToSupervisor.Should().BeFalse();
        res1.Action.Should().NotBeNull();
        res1.Action!.Action.Should().Be(ActionType.Back);
        res1.StateAssessment.Should().Be(GameStateAssessment.Dialog);

        // 2nd attempt (modal persists): yields to VLM supervisor on GPU
        var res2 = strategy.EvaluateFrame(screenshot, sessionState);
        res2.ShouldYieldToSupervisor.Should().BeTrue();
        res2.Reason.Should().Contain("Modal dialog");
        res2.StateAssessment.Should().Be(GameStateAssessment.Dialog);
    }

    private static SKBitmap CreateSyntheticFrame(SKColor drawerColor, SKColor bossButtonColor, bool hasGoldButton)
    {
        int w = 200;
        int h = 400;
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(new SKColor(25, 25, 25));

        // Draw drawer bottom region
        using var drawerPaint = new SKPaint { Color = drawerColor };
        canvas.DrawRect(new SKRect(0, h * 0.55f, w, h * 0.92f), drawerPaint);

        // Draw boss button
        using var bossPaint = new SKPaint { Color = bossButtonColor };
        canvas.DrawRect(new SKRect(w * 0.82f, h * 0.06f, w * 0.96f, h * 0.14f), bossPaint);

        // Draw gold upgrade button if requested
        if (hasGoldButton)
        {
            using var goldPaint = new SKPaint { Color = new SKColor(220, 170, 40) }; // Gold gradient signature
            canvas.DrawRect(new SKRect(w * 0.76f, h * 0.65f, w * 0.94f, h * 0.72f), goldPaint);
        }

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

