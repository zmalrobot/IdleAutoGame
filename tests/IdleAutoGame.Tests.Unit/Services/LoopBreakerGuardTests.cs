using FluentAssertions;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Services;

public class LoopBreakerGuardTests
{
    [Fact]
    public void EvaluateOutcome_WhenActionIsPassive_DoesNotIncrementIneffectiveCount()
    {
        var guard = new LoopBreakerGuard(ineffectiveThreshold: 3, diffThresholdPercentage: 1.5);
        var waitAction = new GameAction
        {
            Action = ActionType.Wait,
            Explanation = "Waiting for animation",
            Parameters = new ActionParameters { DurationMs = 500 }
        };

        bool triggered = guard.EvaluateOutcome(waitAction, visualDifferencePercentage: 0.1, out var escapeAction);

        triggered.Should().BeFalse();
        escapeAction.Should().BeNull();
        guard.ConsecutiveIneffectiveActions.Should().Be(0);
    }

    [Fact]
    public void EvaluateOutcome_WhenVisualDifferenceIsAboveThreshold_ResetsIneffectiveCount()
    {
        var guard = new LoopBreakerGuard(ineffectiveThreshold: 3, diffThresholdPercentage: 1.5);
        var tapAction = new GameAction
        {
            Action = ActionType.Tap,
            Explanation = "Attacking titan",
            Parameters = new ActionParameters { X = 0.5, Y = 0.5 }
        };

        // One ineffective action
        guard.EvaluateOutcome(tapAction, visualDifferencePercentage: 0.5, out _);
        guard.ConsecutiveIneffectiveActions.Should().Be(1);

        // One effective action (>= 1.5%)
        bool triggered = guard.EvaluateOutcome(tapAction, visualDifferencePercentage: 2.5, out var escapeAction);

        triggered.Should().BeFalse();
        escapeAction.Should().BeNull();
        guard.ConsecutiveIneffectiveActions.Should().Be(0);
    }

    [Fact]
    public void EvaluateOutcome_WhenThresholdReachedInMenuState_TriggersBackEscapeAction()
    {
        var guard = new LoopBreakerGuard(ineffectiveThreshold: 3, diffThresholdPercentage: 1.5);
        var menuAction = new GameAction
        {
            Action = ActionType.Tap,
            Explanation = "Trying to close menu",
            GameState = GameStateAssessment.Menu,
            Parameters = new ActionParameters { X = 0.52, Y = 0.26, Target = "close_drawer_attempt" }
        };

        // 1st ineffective attempt
        guard.EvaluateOutcome(menuAction, visualDifferencePercentage: 0.2, out var escape1).Should().BeFalse();
        guard.ConsecutiveIneffectiveActions.Should().Be(1);

        // 2nd ineffective attempt
        guard.EvaluateOutcome(menuAction, visualDifferencePercentage: 0.1, out var escape2).Should().BeFalse();
        guard.ConsecutiveIneffectiveActions.Should().Be(2);

        // 3rd ineffective attempt -> Threshold reached!
        bool triggered = guard.EvaluateOutcome(menuAction, visualDifferencePercentage: 0.3, out var escapeAction);

        triggered.Should().BeTrue();
        escapeAction.Should().NotBeNull();
        escapeAction!.Action.Should().Be(ActionType.KeyPress);
        escapeAction.Parameters?.KeyCode.Should().Be(AndroidKeyCode.Back);
        escapeAction.Explanation.Should().Contain("Loop Breaker triggered");
        guard.ConsecutiveIneffectiveActions.Should().Be(0); // Counter resets upon escape trigger
    }

    [Fact]
    public void EvaluateOutcome_WhenThresholdReachedInCombatState_TriggersCenterArenaTap()
    {
        var guard = new LoopBreakerGuard(ineffectiveThreshold: 2, diffThresholdPercentage: 1.5);
        var combatAction = new GameAction
        {
            Action = ActionType.MultiTap,
            Explanation = "Tapping combat area",
            GameState = GameStateAssessment.Normal,
            Parameters = new ActionParameters { X = 0.1, Y = 0.1, Target = "off_screen_tap" }
        };

        // 1st ineffective attempt
        guard.EvaluateOutcome(combatAction, visualDifferencePercentage: 0.05, out _).Should().BeFalse();

        // 2nd ineffective attempt -> Threshold reached!
        bool triggered = guard.EvaluateOutcome(combatAction, visualDifferencePercentage: 0.1, out var escapeAction);

        triggered.Should().BeTrue();
        escapeAction.Should().NotBeNull();
        escapeAction!.Action.Should().Be(ActionType.Tap);
        escapeAction.Parameters?.X.Should().Be(0.50);
        escapeAction.Parameters?.Y.Should().Be(0.40);
    }

    [Fact]
    public void Reset_ClearsIneffectiveCounter()
    {
        var guard = new LoopBreakerGuard(ineffectiveThreshold: 3, diffThresholdPercentage: 1.5);
        var tapAction = new GameAction
        {
            Action = ActionType.Tap,
            Explanation = "Tapping target",
            Parameters = new ActionParameters { X = 0.5, Y = 0.5 }
        };

        guard.EvaluateOutcome(tapAction, visualDifferencePercentage: 0.2, out _);
        guard.ConsecutiveIneffectiveActions.Should().Be(1);

        guard.Reset();

        guard.ConsecutiveIneffectiveActions.Should().Be(0);
    }
}

