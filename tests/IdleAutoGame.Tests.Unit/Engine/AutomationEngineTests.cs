using FluentAssertions;
using IdleAutoGame.Application.Engine;
using IdleAutoGame.Application.Registry;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Events;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Games.TapTitans2;
using IdleAutoGame.Tests.Unit.Fakes;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Engine;

public class AutomationEngineTests
{
    private readonly FakeDeviceController _deviceController = new();
    private readonly FakeLlmProvider _llmProvider = new();
    private readonly GameRegistry _gameRegistry;
    private readonly SessionRecorder _sessionRecorder = new();
    private readonly AppSettings _settings;

    public AutomationEngineTests()
    {
        _gameRegistry = new GameRegistry([new TapTitans2Definition()]);
        _settings = new AppSettings
        {
            Automation = new AutomationSettings
            {
                EnableFastLoop = false, // Testing pure LLM fallback & mock responses by default
                ObservationIntervalSeconds = 0.05, // Fast for testing
                MaxConsecutiveUnknownStates = 2,
                ErrorPolicy = "pause"
            },
            Llm = new LlmSettings
            {
                MaxRetries = 1
            }
        };
    }

    [Fact]
    public async Task StartAsync_ExecutesActionAndEmitsEvents()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        var executedActions = new List<GameAction>();
        engine.ActionExecuted += (_, e) =>
        {
            if (e.Success) executedActions.Add(e.Action);
        };

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");

        // Allow at least 1 cycle to execute
        await Task.Delay(600);

        await engine.StopAsync();

        engine.State.Should().Be(AutomationState.Stopped);
        executedActions.Should().NotBeEmpty();
        _deviceController.ExecutedCommands.Should().Contain(cmd => cmd.StartsWith("Tap("));
    }

    [Fact]
    public async Task StopAsync_HasAbsolutePriority_StopsImmediately()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(50);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        await engine.StopAsync();
        stopwatch.Stop();

        engine.State.Should().Be(AutomationState.Stopped);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(1000); // Must stop in < 1 second
    }

    [Fact]
    public async Task PauseAndResume_SuspendsAndResumesLoop()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(100);

        await engine.PauseAsync();
        engine.State.Should().Be(AutomationState.Paused);

        // Wait a brief moment to ensure any in-flight loop cycle settles its pause transition
        await Task.Delay(50);
        int countWhilePaused = _deviceController.ExecutedCommands.Count;
        await Task.Delay(200);

        // No new commands should be executed while paused
        _deviceController.ExecutedCommands.Count.Should().Be(countWhilePaused);

        await engine.ResumeAsync();
        await Task.Delay(200);

        // Resumed, so new commands execute
        _deviceController.ExecutedCommands.Count.Should().BeGreaterThan(countWhilePaused);

        await engine.StopAsync();
    }

    [Fact]
    public async Task PolicyViolation_ForbiddenShopArea_SkipsExecution()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        // LLM proposes tapping bottom-right shop tab (X: 0.90, Y: 0.95)
        _llmProvider.NextResponses.Enqueue(new LlmResponse
        {
            IsSuccess = true,
            ParsedAction = new GameAction
            {
                Action = ActionType.Tap,
                Parameters = new ActionParameters { X = 0.90, Y = 0.95 },
                Explanation = "Tap bottom shop tab",
                Confidence = 0.9,
                GameState = GameStateAssessment.Normal
            }
        });

        var cycleResults = new List<CycleRecord>();
        engine.CycleCompleted += (_, c) => cycleResults.Add(c);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(150);
        await engine.StopAsync();

        cycleResults.Should().NotBeEmpty();
        var cycleResult = cycleResults[0];
        cycleResult.ValidationPassed.Should().BeFalse();
        cycleResult.ActionExecuted.Should().BeFalse();
        cycleResult.Errors.Should().Contain(e => e.Contains("forbidden region"));
    }

    [Fact]
    public async Task ConsecutiveUnknownStates_ExceedingThreshold_TriggersAutoPause()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        // Queue unknown game state responses
        for (int i = 0; i < 3; i++)
        {
            _llmProvider.NextResponses.Enqueue(new LlmResponse
            {
                IsSuccess = true,
                ParsedAction = new GameAction
                {
                    Action = ActionType.Wait,
                    Explanation = "Screen not recognized",
                    Confidence = 0.3,
                    GameState = GameStateAssessment.Unknown,
                    WaitAfterMs = 50
                }
            });
        }

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(400);

        // Threshold is 2 -> should be auto-paused
        engine.State.Should().Be(AutomationState.Paused);

        await engine.StopAsync();
    }

    [Fact]
    public async Task Execution_MapsNormalizedCoordinatesToAbsolutePixels()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        _deviceController.ScreenResolution = new Resolution(1000, 2000);

        // Propose tapping (0.5, 0.25) -> abs (500, 500)
        _llmProvider.NextResponses.Enqueue(new LlmResponse
        {
            IsSuccess = true,
            ParsedAction = new GameAction
            {
                Action = ActionType.Tap,
                Parameters = new ActionParameters { X = 0.5, Y = 0.25 },
                Explanation = "Tap upper middle",
                Confidence = 1.0,
                GameState = GameStateAssessment.Normal
            }
        });

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(150);
        await engine.StopAsync();

        // 0.5 * 999 = 500, 0.25 * 1999 = 500
        _deviceController.ExecutedCommands.Should().Contain(cmd => cmd.Contains("Tap(device-1, 500, 500)"));
    }

    [Fact]
    public async Task PauseAsync_CancelsInFlightCycleAndIsIdempotent()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(50);

        // First pause
        await engine.PauseAsync("User paused test 1");
        engine.State.Should().Be(AutomationState.Paused);

        // Idempotent second pause
        await engine.PauseAsync("User paused test 2");
        engine.State.Should().Be(AutomationState.Paused);

        int countWhilePaused = _deviceController.ExecutedCommands.Count;
        await Task.Delay(150);
        _deviceController.ExecutedCommands.Count.Should().Be(countWhilePaused);

        await engine.ResumeAsync();
        await Task.Delay(150);
        _deviceController.ExecutedCommands.Count.Should().BeGreaterThan(countWhilePaused);

        await engine.StopAsync();
    }

    [Fact]
    public async Task EmergencyStopAsync_TerminatesImmediately()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(50);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await engine.EmergencyStopAsync();
        sw.Stop();

        engine.State.Should().Be(AutomationState.Stopped);
        sw.ElapsedMilliseconds.Should().BeLessThan(500);
    }

    [Fact]
    public async Task Execution_MultiTap_ExecutesCountWithInterval()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        _deviceController.ScreenResolution = new Resolution(1000, 2000);

        // Propose tapping 3 times with 15ms interval
        _llmProvider.NextResponses.Enqueue(new LlmResponse
        {
            IsSuccess = true,
            ParsedAction = new GameAction
            {
                Action = ActionType.Tap,
                Parameters = new ActionParameters { X = 0.5, Y = 0.5, Count = 3, IntervalMs = 15 },
                Explanation = "Tap 3 times fast",
                Confidence = 1.0,
                GameState = GameStateAssessment.Normal
            }
        });

        var executedEvents = new List<ActionExecutedEvent>();
        engine.ActionExecuted += (_, e) => executedEvents.Add(e);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(200);
        await engine.StopAsync();

        executedEvents.Should().NotBeEmpty();
        executedEvents[0].Action.Parameters.Count.Should().Be(3);
        executedEvents[0].ErrorMessage.Should().Contain("Tapped 3/3 times");

        var tapCommands = _deviceController.ExecutedCommands.FindAll(c => c.StartsWith("Tap("));
        tapCommands.Count.Should().BeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task StopAsync_TransitionsToStopped_WithoutErrorState()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(50);

        await engine.StopAsync();

        engine.State.Should().Be(AutomationState.Stopped);
        engine.PauseReason.Should().Contain("stopped by the user");
    }

    [Fact]
    public async Task EmergencyStopAsync_SetsStoppedAndCleansErrors()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(50);

        await engine.EmergencyStopAsync();

        engine.State.Should().Be(AutomationState.Stopped);
        engine.PauseReason.Should().Contain("Emergency shutdown");
    }

    [Fact]
    public async Task Engine_EmitsLlmChunkReceived_DuringInference()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        var receivedChunks = new List<LlmOutputChunk>();
        engine.LlmChunkReceived += (_, chunk) =>
        {
            lock (receivedChunks)
            {
                receivedChunks.Add(chunk);
            }
        };

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(300);
        await engine.StopAsync();

        receivedChunks.Should().NotBeEmpty();
        receivedChunks.Should().Contain(c => c.State == LlmStreamState.Preparing);
        receivedChunks.Should().Contain(c => c.State == LlmStreamState.Streaming);
        receivedChunks.Should().Contain(c => c.State == LlmStreamState.Completed);

        // All chunks from the same inference share the same Correlation ID
        var firstInferenceId = receivedChunks[0].InferenceId;
        firstInferenceId.Should().NotBeNullOrWhiteSpace();
        receivedChunks.Where(c => c.InferenceId == firstInferenceId).Should().HaveCountGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task CycleExecution_CapturesSystemAndUserPromptsSent()
    {
        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, _settings);

        CycleRecord? recordedCycle = null;
        engine.CycleCompleted += (_, c) => recordedCycle = c;

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(400);
        await engine.StopAsync();

        recordedCycle.Should().NotBeNull();
        recordedCycle!.SystemPromptSent.Should().NotBeNullOrWhiteSpace();
        recordedCycle.SystemPromptSent.Should().Contain("autonomous mobile gaming agent");
        recordedCycle.SystemPromptSent.Should().Contain("MANDATORY STARTUP WORKFLOW");

        recordedCycle.UserPromptSent.Should().NotBeNullOrWhiteSpace();
        recordedCycle.UserPromptSent.Should().Contain("SESSION STATE:");
        recordedCycle.UserPromptSent.Should().Contain("initialization_complete");
    }

    [Fact]
    public async Task Engine_WithFastLoopEnabled_ExecutesDeterministicActionsWithoutLlm()
    {
        var settings = _settings.Clone();
        settings.Automation.EnableFastLoop = true;
        settings.Automation.ObservationIntervalSeconds = 0.01;

        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, settings);

        var executedActions = new List<GameAction>();
        var cycleRecords = new List<CycleRecord>();

        engine.ActionExecuted += (_, e) =>
        {
            if (e.Success) executedActions.Add(e.Action);
        };
        engine.CycleCompleted += (_, c) => cycleRecords.Add(c);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(400);
        await engine.StopAsync();

        executedActions.Should().NotBeEmpty();
        cycleRecords.Should().NotBeEmpty();

        // Fast loop cycles have LlmLatencyMs == 0 and produce FastLoop actions
        cycleRecords.Should().Contain(c => c.RawResponse.StartsWith("[FastLoop", StringComparison.OrdinalIgnoreCase));
        cycleRecords.Where(c => c.RawResponse.StartsWith("[FastLoop", StringComparison.OrdinalIgnoreCase))
            .All(c => c.LlmLatencyMs == 0).Should().BeTrue();
    }

    [Fact]
    public async Task Engine_WithDefaultAppSettings_HasFastLoopEnabledByDefault()
    {
        var defaultSettings = new AppSettings();
        defaultSettings.Automation.EnableFastLoop.Should().BeTrue("FastLoop must be enabled by default in the real application");
        defaultSettings.Automation.ObservationIntervalSeconds = 0.01;

        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, defaultSettings);

        var cycleRecords = new List<CycleRecord>();
        engine.CycleCompleted += (_, c) => cycleRecords.Add(c);

        await engine.StartAsync("device-1", "tap-titans-2", "llava-7b");
        await Task.Delay(300);
        await engine.StopAsync();

        cycleRecords.Should().NotBeEmpty();
        cycleRecords[0].DecisionSource.Should().Be("FastLoop");
        cycleRecords[0].LlmLatencyMs.Should().Be(0);
    }
}
