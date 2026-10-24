using FluentAssertions;
using IdleAutoGame.Application.Validation;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Infrastructure.Llm;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Validation;

/// <summary>
/// Regression tests verifying that real LLM payloads extracted from actual game runs
/// (such as sessions stored in SQLite data.db) parse and pass semantic validation.
/// </summary>
public sealed class RealPayloadRegressionTests
{
    [Fact]
    public void RealLlmPayload_FromDatabaseSession_WithIntervalMsZero_ParsesAndPassesValidation()
    {
        // Exact raw JSON emitted by the real LLM in session 8c11fb38-8cda-4366-9034-b8cc3320101b
        const string rawLlmJson = """
            {
              "action": "tap",
              "parameters": {
                "x": 0.1,
                "y": 0.94,
                "count": 1,
                "interval_ms": 0,
                "target": "Sword Master tab"
              },
              "category": "normal",
              "game_state": "menu",
              "confidence": 0.95,
              "explanation": "Session initialization requires checking Sword Master upgrades. Tap the Sword Master tab to proceed."
            }
            """;

        // 1. Parsing
        var parseSuccess = LlmResponseParser.TryParse(rawLlmJson, out var action, out var error);
        parseSuccess.Should().BeTrue($"LlmResponseParser must parse real payload, error: {error}");
        action.Should().NotBeNull();
        action!.Action.Should().Be(ActionType.Tap);
        action.Parameters.X.Should().Be(0.1);
        action.Parameters.Y.Should().Be(0.94);
        action.Parameters.Count.Should().Be(1);

        // 2. Semantic Action Validation
        var validationResult = ActionValidator.Validate(action);
        validationResult.IsValid.Should().BeTrue("A single Tap with interval_ms: 0 must not be rejected by ActionValidator");
        validationResult.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(null)]
    [InlineData(50)]
    public void TapAction_SingleTap_AnyIntervalMs_IsValid(int? intervalMs)
    {
        var action = new GameAction
        {
            Action = ActionType.Tap,
            Parameters = new ActionParameters
            {
                X = 0.5,
                Y = 0.5,
                Count = 1,
                IntervalMs = intervalMs,
                Target = "AnyTarget"
            },
            Explanation = "Test single tap",
            Confidence = 0.9
        };

        var result = ActionValidator.Validate(action);
        result.IsValid.Should().BeTrue($"Single tap with IntervalMs={intervalMs} must always be valid");
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void MultiTapAction_WithIntervalZero_DoesNotFailValidation()
    {
        var action = new GameAction
        {
            Action = ActionType.MultiTap,
            Parameters = new ActionParameters
            {
                X = 0.5,
                Y = 0.42,
                Count = 5,
                IntervalMs = 0,
                Target = "Combat target"
            },
            Explanation = "Rapid combat bursts",
            Confidence = 0.9
        };

        var result = ActionValidator.Validate(action);
        result.IsValid.Should().BeTrue("MultiTap with interval 0 should not be rejected, allowing fallback to default timing");
    }

    [Fact]
    public void DoubleTapAction_WithIntervalZero_DoesNotFailValidation()
    {
        var action = new GameAction
        {
            Action = ActionType.DoubleTap,
            Parameters = new ActionParameters
            {
                X = 0.85,
                Y = 0.78,
                IntervalMs = 0,
                Target = "Upgrade button"
            },
            Explanation = "Double tap upgrade",
            Confidence = 0.95
        };

        var result = ActionValidator.Validate(action);
        result.IsValid.Should().BeTrue("DoubleTap with interval 0 should not be rejected, allowing fallback to default timing");
    }
}

