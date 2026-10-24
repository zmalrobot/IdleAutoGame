using FluentAssertions;
using IdleAutoGame.Application.Engine;
using IdleAutoGame.Application.Registry;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Games.TapTitans2;
using IdleAutoGame.Tests.Unit.Fakes;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Engine;

public sealed class PeriodicSupervisorTests
{
    private readonly FakeDeviceController _deviceController = new();
    private readonly FakeLlmProvider _llmProvider = new();
    private readonly GameRegistry _gameRegistry;
    private readonly SessionRecorder _sessionRecorder = new();

    public PeriodicSupervisorTests()
    {
        _gameRegistry = new GameRegistry([new TapTitans2Definition()]);
    }

    [Fact]
    public async Task AutomationEngine_TriggersVlmSupervisor_AtConfiguredPeriodicInterval()
    {
        var settings = new AppSettings
        {
            Automation = new AutomationSettings
            {
                EnableFastLoop = true,
                PeriodicSupervisorIntervalCycles = 3, // Trigger VLM on cycle #3, #6, etc.
                ObservationIntervalSeconds = 0.01,
                ErrorPolicy = "pause"
            },
            Llm = new LlmSettings { MaxRetries = 1 }
        };

        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, settings);

        var recordedCycles = new List<CycleRecord>();
        engine.CycleCompleted += (_, cycle) =>
        {
            lock (recordedCycles)
            {
                recordedCycles.Add(cycle);
            }
        };

        await engine.StartAsync("device-1", "tap-titans-2", "vlm-model");

        // Wait until at least 3 cycles complete
        var timeout = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < timeout)
        {
            lock (recordedCycles)
            {
                if (recordedCycles.Count >= 3) break;
            }
            await Task.Delay(30);
        }

        await engine.StopAsync();

        List<CycleRecord> snapshot;
        lock (recordedCycles)
        {
            snapshot = recordedCycles.ToList();
        }

        snapshot.Should().HaveCountGreaterThanOrEqualTo(3);

        // Cycle 1 and 2: FastLoop deterministic execution (0 LLM tokens, 0ms latency)
        snapshot[0].DecisionSource.Should().Be("FastLoop");
        snapshot[0].LlmLatencyMs.Should().Be(0);

        snapshot[1].DecisionSource.Should().Be("FastLoop");
        snapshot[1].LlmLatencyMs.Should().Be(0);

        // Cycle 3: Periodic VLM Supervisor Checkpoint
        snapshot[2].DecisionSource.Should().Be("VlmSupervisor");
        snapshot[2].EscalationReason.Should().Contain("Controllo periodico di supervisione strategica VLM (Ciclo #3)");
        snapshot[2].LlmLatencyMs.Should().BeGreaterThan(0);

        _llmProvider.CapturedRequests.Should().NotBeEmpty("VLM model was invoked on GPU for periodic strategic checkpoint");
    }

    [Fact]
    public async Task AutomationEngine_WhenPeriodicIntervalIsZero_NeverInvokesLlmPeriodically()
    {
        var settings = new AppSettings
        {
            Automation = new AutomationSettings
            {
                EnableFastLoop = true,
                PeriodicSupervisorIntervalCycles = 0, // Disabled
                ObservationIntervalSeconds = 0.01,
                ErrorPolicy = "pause"
            },
            Llm = new LlmSettings { MaxRetries = 1 }
        };

        using var engine = new AutomationEngine(_deviceController, _llmProvider, _gameRegistry, _sessionRecorder, settings);

        var recordedCycles = new List<CycleRecord>();
        engine.CycleCompleted += (_, cycle) =>
        {
            lock (recordedCycles)
            {
                recordedCycles.Add(cycle);
            }
        };

        await engine.StartAsync("device-1", "tap-titans-2", "vlm-model");

        var timeout = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < timeout)
        {
            lock (recordedCycles)
            {
                if (recordedCycles.Count >= 3) break;
            }
            await Task.Delay(30);
        }

        await engine.StopAsync();

        List<CycleRecord> snapshot;
        lock (recordedCycles)
        {
            snapshot = recordedCycles.ToList();
        }

        snapshot.Should().HaveCountGreaterThanOrEqualTo(3);
        snapshot.All(c => c.DecisionSource == "FastLoop").Should().BeTrue();
        _llmProvider.CapturedRequests.Should().BeEmpty();
    }
}

