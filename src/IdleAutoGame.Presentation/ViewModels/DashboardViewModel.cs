using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IdleAutoGame.Application.Engine;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Infrastructure.Llm;
using IdleAutoGame.Presentation.Services;

namespace IdleAutoGame.Presentation.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private readonly IAutomationEngine _engine;
    private readonly IConfigurationService _configService;
    private readonly IGameRegistry _gameRegistry;
    private readonly IGamePolicyService _policyService;
    private readonly IActiveContextService _activeContext;
    private readonly DeviceService? _deviceService;
    private readonly IClipboardService _clipboardService;

    [ObservableProperty]
    private AutomationState _state = AutomationState.Idle;

    partial void OnStateChanged(AutomationState value)
    {
        UpdateCommandStates();
        UpdateAgentDisplayState();
    }

    [ObservableProperty]
    private string? _pauseReason;

    // ACTIVE MODEL CONTEXT
    [ObservableProperty]
    private string _activeModelName = "Nessuno";

    [ObservableProperty]
    private string _activeModelId = "None";

    [ObservableProperty]
    private string _activeModelProvider = "None";

    [ObservableProperty]
    private string _activeModelStatus = "Not ready";

    [ObservableProperty]
    private bool _activeModelIsReady;

    // ACTIVE DEVICE CONTEXT
    [ObservableProperty]
    private string _activeDeviceDisplayName = "Nessuno";

    [ObservableProperty]
    private string _activeDeviceSerial = "None";

    [ObservableProperty]
    private string _activeDeviceConnectionType = "N/A";

    [ObservableProperty]
    private string _activeDeviceStatus = "Non connesso";

    [ObservableProperty]
    private bool _activeDeviceIsConnected;

    // ACTIVE GAME CONTEXT
    [ObservableProperty]
    private string _activeGameId = "tap-titans-2";

    [ObservableProperty]
    private string _activeGameName = "None";

    [ObservableProperty]
    private string _activeGamePackage = "None";

    [ObservableProperty]
    private string _activeGameDetectionStatus = "Waiting for verification";

    [ObservableProperty]
    private bool _activeGameIsForeground;

    // ACTIVE GUARD CONTEXT
    [ObservableProperty]
    private string _guardStatusText = "Inizializzazione...";

    [ObservableProperty]
    private string _guardDetailText = "No verification performed.";

    [ObservableProperty]
    private bool _guardIsValid;

    [ObservableProperty]
    private bool _guardIsTransient;

    [ObservableProperty]
    private bool _guardIsMismatch;

    // AGENT DISPLAY CONTEXT
    [ObservableProperty]
    private string _agentStateText = "IDLE";

    [ObservableProperty]
    private string _agentDetailText = "Ready to start";

    // POLICIES & CONTROLS
    [ObservableProperty]
    private bool _allowPremiumCurrency;

    [ObservableProperty]
    private bool _allowCreditPurchases;

    [ObservableProperty]
    private string _lastActionType = "None";

    [ObservableProperty]
    private string _lastActionExplanation = "Waiting for session start...";

    [ObservableProperty]
    private double _lastActionConfidence = 1.0;

    [ObservableProperty]
    private GameStateAssessment _lastGameState = GameStateAssessment.Normal;

    [ObservableProperty]
    private int _cyclesCount;

    [ObservableProperty]
    private int _actionsCount;

    [ObservableProperty]
    private int _errorsCount;

    [ObservableProperty]
    private long _lastLatencyMs;

    [ObservableProperty]
    private string _newOverrideText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<UserOverride> _activeOverrides = new();

    [ObservableProperty]
    private ObservableCollection<CycleRecord> _recentCycles = new();

    private readonly AiDecisionDetailsViewModel _aiDecisionDetailsVm;
    private readonly LocalLlamaProvider? _localProvider;
    private readonly IModelManager? _modelManager;
    private Avalonia.Controls.Window? _decisionWindow;

    public AiDecisionDetailsViewModel AiDecisionDetails => _aiDecisionDetailsVm;

    [ObservableProperty]
    private int _currentPipelineStep = 0; // 0=Idle, 1=Cattura, 2=Diff & Guard, 3=Decisione, 4=Validazione, 5=Esecuzione, 6=Cooldown

    public bool IsStep1Active => CurrentPipelineStep == 1;
    public bool IsStep2Active => CurrentPipelineStep == 2;
    public bool IsStep3Active => CurrentPipelineStep == 3;
    public bool IsStep4Active => CurrentPipelineStep == 4;
    public bool IsStep5Active => CurrentPipelineStep == 5;
    public bool IsStep6Active => CurrentPipelineStep == 6;

    [ObservableProperty]
    private double? _lastVisualDiffPercentage;

    [ObservableProperty]
    private string _lastVisualDiffText = "-";

    [ObservableProperty]
    private string _loopBreakerStatusText = "OK (0/3)";

    [ObservableProperty]
    private string _loopBreakerStatusColor = "#4EC9B0";

    [ObservableProperty]
    private string _decisionSource = "VlmSupervisor";

    [ObservableProperty]
    private string _decisionSourceBadgeText = "⚡ FAST-LOOP [0 TOKEN]";

    [ObservableProperty]
    private string _decisionSourceBadgeColor = "#4EC9B0";

    [ObservableProperty]
    private string _llmStatusDetail = "Ready";

    [ObservableProperty]
    private string _llmPhaseText = "Ready";

    [ObservableProperty]
    private bool _isLlmWarmingUp;

    [ObservableProperty]
    private string _executionBackendBadgeText = "CPU";

    [ObservableProperty]
    private string _executionBackendBadgeTooltip = "Running on host processor (CPU)";

    [ObservableProperty]
    private bool _isGpuActive;

    [ObservableProperty]
    private bool _enableFastLoop = true;

    public bool CanStart => State is AutomationState.Idle or AutomationState.Stopped or AutomationState.Error;
    public bool CanPause => State is not (AutomationState.Idle or AutomationState.Stopped or AutomationState.Error or AutomationState.Paused or AutomationState.ActivityLost or AutomationState.PolicyBlocked or AutomationState.Stopping);
    public bool CanResume => State is AutomationState.Paused or AutomationState.ActivityLost or AutomationState.PolicyBlocked;
    public bool CanStop => State is not (AutomationState.Idle or AutomationState.Stopped);
    public bool CanEmergencyStop => State is not (AutomationState.Idle or AutomationState.Stopped);
    public bool IsPausedOrAlert => State is AutomationState.Paused or AutomationState.ActivityLost or AutomationState.PolicyBlocked or AutomationState.Error;

    public string PremiumCurrencyStatusText => AllowPremiumCurrency ? "ON" : "OFF";
    public string CreditPurchasesStatusText => AllowCreditPurchases ? "ON" : "OFF";

    [ObservableProperty]
    private string? _lastSystemPrompt;

    [ObservableProperty]
    private string? _lastUserPrompt;

    [ObservableProperty]
    private CycleRecord? _selectedRecentCycle;

    public string? SelectedCycleSystemPrompt => SelectedRecentCycle?.SystemPromptSent ?? LastSystemPrompt;

    public string? SelectedCycleUserPrompt => SelectedRecentCycle?.UserPromptSent ?? LastUserPrompt;

    partial void OnSelectedRecentCycleChanged(CycleRecord? value)
    {
        OnPropertyChanged(nameof(SelectedCycleSystemPrompt));
        OnPropertyChanged(nameof(SelectedCycleUserPrompt));
    }

    [RelayCommand]
    public async Task CopyLastSystemPromptAsync()
    {
        var text = SelectedCycleSystemPrompt;
        if (!string.IsNullOrWhiteSpace(text))
        {
            await _clipboardService.SetTextAsync(text).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    public async Task CopyLastUserPromptAsync()
    {
        var text = SelectedCycleUserPrompt;
        if (!string.IsNullOrWhiteSpace(text))
        {
            await _clipboardService.SetTextAsync(text).ConfigureAwait(false);
        }
    }

    public DashboardViewModel(
        IAutomationEngine engine,
        IConfigurationService configService,
        IGameRegistry gameRegistry,
        IActiveContextService activeContext,
        IGamePolicyService? policyService = null,
        DeviceService? deviceService = null,
        AiDecisionDetailsViewModel? aiDecisionDetailsVm = null,
        LocalLlamaProvider? localProvider = null,
        IModelManager? modelManager = null,
        IClipboardService? clipboardService = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        _gameRegistry = gameRegistry ?? throw new ArgumentNullException(nameof(gameRegistry));
        _activeContext = activeContext ?? throw new ArgumentNullException(nameof(activeContext));
        _policyService = policyService ?? new GamePolicyService(configService);
        _deviceService = deviceService;
        _clipboardService = clipboardService ?? new AvaloniaClipboardService();
        _aiDecisionDetailsVm = aiDecisionDetailsVm ?? new AiDecisionDetailsViewModel(engine, configService, _clipboardService);
        _localProvider = localProvider;
        _modelManager = modelManager;

        _engine.StateChanged += OnEngineStateChanged;
        _engine.CycleCompleted += OnEngineCycleCompleted;
        _engine.ActionExecuted += OnEngineActionExecuted;
        _engine.LlmChunkReceived += OnEngineLlmChunkReceived;
        _activeContext.ContextChanged += OnActiveContextChanged;

        if (_localProvider != null)
        {
            _localProvider.StatusChanged += OnLocalLlamaStatusChanged;
            LlmStatusDetail = _localProvider.CurrentStatus;
            LlmPhaseText = _localProvider.CurrentPhase.ToString();
            IsLlmWarmingUp = _localProvider.CurrentPhase == LlmLifecyclePhase.WarmingUp;
            UpdateBackendBadge();
        }

        // Initialize policy from current default game
        var defaultId = _configService.Current.Games.DefaultGameId ?? "tap-titans-2";
        ActiveGameId = defaultId;
        var policy = _policyService.GetEffectivePolicy(defaultId);
        _allowPremiumCurrency = policy.AllowPremiumCurrency;
        _allowCreditPurchases = policy.AllowCreditPurchases;
        _enableFastLoop = _configService.Current.Automation.EnableFastLoop;

        UpdateCommandStates();
        SyncFromActiveContext();
    }

    partial void OnEnableFastLoopChanged(bool value)
    {
        var current = _configService.Current;
        if (current.Automation.EnableFastLoop != value)
        {
            current.Automation.EnableFastLoop = value;
            _ = _configService.UpdateSettingsAsync(current);
        }
    }

    private void UpdateBackendBadge()
    {
        if (_localProvider == null || !_localProvider.IsModelLoaded)
        {
            ExecutionBackendBadgeText = "Not loaded";
            ExecutionBackendBadgeTooltip = "No local LLM model currently loaded in memory.";
            IsGpuActive = false;
            return;
        }

        switch (_localProvider.CurrentBackend)
        {
            case ExecutionBackend.VulkanGpu:
                ExecutionBackendBadgeText = "GPU Vulkan";
                ExecutionBackendBadgeTooltip = $"Full offload on Vulkan GPU: {_localProvider.ActualOffloadedLayers}/{_localProvider.TotalModelLayers} layers ({_localProvider.ActiveGpuDeviceName ?? "GPU device"}).";
                IsGpuActive = true;
                break;
            case ExecutionBackend.VulkanGpuPartial:
                ExecutionBackendBadgeText = $"CPU + GPU Vulkan ({_localProvider.ActualOffloadedLayers}L)";
                ExecutionBackendBadgeTooltip = $"Partial offload: {_localProvider.ActualOffloadedLayers}/{_localProvider.TotalModelLayers} layers su GPU ({_localProvider.ActiveGpuDeviceName ?? "GPU device"}), the rest on CPU.";
                IsGpuActive = true;
                break;
            case ExecutionBackend.Cpu:
            default:
                ExecutionBackendBadgeText = "CPU";
                ExecutionBackendBadgeTooltip = _localProvider.GpuState == GpuUsageState.Failed
                    ? "GPU initialization failed; CPU fallback active."
                    : "Full execution on host CPU processor.";
                IsGpuActive = false;
                break;
        }
    }

    private void OnLocalLlamaStatusChanged(object? sender, LlmStatusChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            LlmStatusDetail = e.Message;
            LlmPhaseText = e.Phase switch
            {
                LlmLifecyclePhase.WarmingUp => "🔥 WARMUP",
                LlmLifecyclePhase.LoadingWeights => "📦 CARICAMENTO PESI",
                LlmLifecyclePhase.AllocatingContext => "⚙️ CONTEXT",
                LlmLifecyclePhase.Inferring => "🧠 INFERENCE",
                LlmLifecyclePhase.Ready => "✅ READY/WARM",
                LlmLifecyclePhase.Error => "❌ ERROR",
                _ => e.Phase.ToString().ToUpperInvariant()
            };
            IsLlmWarmingUp = e.Phase == LlmLifecyclePhase.WarmingUp;
            UpdateBackendBadge();
        });
    }

    private static void RunOnUi(Action action)
    {
        if (global::Avalonia.Application.Current == null || Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private void OnEngineLlmChunkReceived(object? sender, LlmOutputChunk e)
    {
        RunOnUi(() =>
        {
            if (!string.IsNullOrWhiteSpace(e.SystemPrompt) && LastSystemPrompt != e.SystemPrompt)
            {
                LastSystemPrompt = e.SystemPrompt;
                OnPropertyChanged(nameof(SelectedCycleSystemPrompt));
            }

            if (!string.IsNullOrWhiteSpace(e.UserPrompt) && LastUserPrompt != e.UserPrompt)
            {
                LastUserPrompt = e.UserPrompt;
                OnPropertyChanged(nameof(SelectedCycleUserPrompt));
            }

            if (e.State == LlmStreamState.Streaming)
            {
                var tps = e.TokensPerSecond.HasValue ? $" ({e.TokensPerSecond.Value:F1} t/s)" : "";
                LlmPhaseText = $"🧠 STREAMING #{e.TotalTokensSoFar ?? e.ChunkIndex}{tps}";
                LlmStatusDetail = $"Token #{e.TotalTokensSoFar ?? e.ChunkIndex} in streaming{tps}";
            }
            else if (e.State == LlmStreamState.Inferring)
            {
                LlmPhaseText = "🧠 INFERENCE...";
                LlmStatusDetail = "Waiting for the first token...";
            }
            else if (e.State == LlmStreamState.Preparing)
            {
                LlmPhaseText = "⚙️ PREPARAZIONE";
                LlmStatusDetail = "Preparing prompt and processing frame...";
            }
            else if (e.State == LlmStreamState.Completed)
            {
                var tps = e.TokensPerSecond.HasValue ? $" @ {e.TokensPerSecond.Value:F1} t/s" : "";
                LlmPhaseText = "✅ COMPLETATO";
                LlmStatusDetail = $"Generati {e.TotalTokensSoFar ?? 0} token in {e.ElapsedMs} ms{tps}";
            }
            else if (e.State == LlmStreamState.Cancelled)
            {
                LlmPhaseText = "⚠️ CANCELLED";
                LlmStatusDetail = "Inference cancelled";
            }
            else if (e.State == LlmStreamState.Failed)
            {
                LlmPhaseText = "❌ FALLITA";
                LlmStatusDetail = e.Error ?? "Inference error";
            }
        });
    }

    private void OnActiveContextChanged(object? sender, ActiveContextChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(SyncFromActiveContext);
    }

    private void SyncFromActiveContext()
    {
        // 1. Model
        var model = _activeContext.ActiveModel;
        ActiveModelId = model.ModelId;
        ActiveModelName = model.DisplayName;
        ActiveModelProvider = model.Provider;
        ActiveModelStatus = model.Status;
        ActiveModelIsReady = model.IsReady;

        // 2. Device
        var device = _activeContext.ActiveDevice;
        ActiveDeviceSerial = device.Serial;
        ActiveDeviceDisplayName = device.DisplayName;
        ActiveDeviceConnectionType = device.ConnectionType.ToString();
        ActiveDeviceStatus = device.State.ToString();
        ActiveDeviceIsConnected = device.IsConnected && !string.IsNullOrWhiteSpace(device.Serial) && device.Serial != "None";

        // 3. Game
        var game = _activeContext.ActiveGame;
        ActiveGameId = game.GameId;
        ActiveGameName = game.Name;
        ActiveGamePackage = game.ExpectedPackageName ?? "Qualsiasi";
        ActiveGameDetectionStatus = game.DetectionStatus;
        ActiveGameIsForeground = game.IsForeground;

        // 4. Guard
        var guard = _activeContext.ActiveGuard;
        GuardIsValid = guard.IsValid;
        GuardIsTransient = guard.Status == ActivityCheckStatus.TransientAcceptable;
        GuardIsMismatch = guard.Status is ActivityCheckStatus.ActivityMismatch or ActivityCheckStatus.PackageMismatch or ActivityCheckStatus.Error;

        GuardStatusText = guard.Status switch
        {
            ActivityCheckStatus.Valid => "OK (Valido)",
            ActivityCheckStatus.TransientAcceptable => "OK (Transitoria)",
            ActivityCheckStatus.ActivityMismatch => "INVALID ACTIVITY",
            ActivityCheckStatus.PackageMismatch => "PACKAGE NON CORRISPONDENTE",
            ActivityCheckStatus.Unknown => "NON RILEVATO",
            _ => "ERROR"
        };

        var curPkg = guard.CurrentPackage ?? "N/A";
        var curAct = guard.CurrentActivity ?? "N/A";
        var expPkg = guard.ExpectedPackage ?? "N/A";
        GuardDetailText = $"Rilevato: {curPkg}/{curAct} | Atteso: {expPkg}";

        // 5. Agent
        UpdateAgentDisplayState();

        // 6. LLM Backend Badge
        UpdateBackendBadge();
    }

    private void UpdateAgentDisplayState()
    {
        AgentStateText = State switch
        {
            AutomationState.Idle => "IDLE",
            AutomationState.Starting => "AVVIO",
            AutomationState.Observing => "OBSERVATION",
            AutomationState.Analyzing => "ANALISI",
            AutomationState.Deciding => "DECISIONE",
            AutomationState.Validating => "VALIDATION",
            AutomationState.Executing => "EXECUTION",
            AutomationState.Waiting => "WAITING",
            AutomationState.Paused => "PAUSED",
            AutomationState.ActivityLost => "ACTIVITY LOST",
            AutomationState.PolicyBlocked => "POLICY BLOCK",
            AutomationState.Stopping => "STOPPING",
            AutomationState.Stopped => "STOPPED",
            AutomationState.Error => "ERROR",
            _ => State.ToString().ToUpperInvariant()
        };

        AgentDetailText = !string.IsNullOrWhiteSpace(PauseReason)
            ? PauseReason
            : _activeContext.ActiveAgent.StateDescription;
    }

    partial void OnAllowPremiumCurrencyChanged(bool value)
    {
        OnPropertyChanged(nameof(PremiumCurrencyStatusText));
        _ = _policyService.UpdatePolicyAsync(ActiveGameId, value, AllowCreditPurchases);
    }

    partial void OnAllowCreditPurchasesChanged(bool value)
    {
        OnPropertyChanged(nameof(CreditPurchasesStatusText));
        _ = _policyService.UpdatePolicyAsync(ActiveGameId, AllowPremiumCurrency, value);
    }

    private void OnEngineStateChanged(object? sender, IdleAutoGame.Core.Events.AutomationStateChangedEvent e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            State = e.CurrentState;
            PauseReason = e.Reason ?? _engine.PauseReason;
            _activeContext.UpdateAgentState(e.CurrentState, PauseReason);

            CurrentPipelineStep = e.CurrentState switch
            {
                AutomationState.Observing => 1,
                AutomationState.Deciding => 2,
                AutomationState.Analyzing => 3,
                AutomationState.Validating => 4,
                AutomationState.Executing => 5,
                AutomationState.Waiting => 6,
                _ => 0
            };

            OnPropertyChanged(nameof(IsStep1Active));
            OnPropertyChanged(nameof(IsStep2Active));
            OnPropertyChanged(nameof(IsStep3Active));
            OnPropertyChanged(nameof(IsStep4Active));
            OnPropertyChanged(nameof(IsStep5Active));
            OnPropertyChanged(nameof(IsStep6Active));

            UpdateCommandStates();
            OnPropertyChanged(nameof(IsPausedOrAlert));
        });
    }

    private void OnEngineCycleCompleted(object? sender, CycleRecord cycle)
    {
        Dispatcher.UIThread.Post(() =>
        {
            CyclesCount = cycle.CycleNumber;
            LastLatencyMs = cycle.LlmLatencyMs;
            LastSystemPrompt = cycle.SystemPromptSent;
            LastUserPrompt = cycle.UserPromptSent;
            OnPropertyChanged(nameof(SelectedCycleSystemPrompt));
            OnPropertyChanged(nameof(SelectedCycleUserPrompt));

            LastVisualDiffPercentage = cycle.VisualDiffPercentage;
            if (cycle.VisualDiffPercentage.HasValue)
            {
                bool isEff = cycle.IsActionEffective ?? (cycle.VisualDiffPercentage.Value >= 1.5);
                LastVisualDiffText = $"{cycle.VisualDiffPercentage.Value:F1}% ({(isEff ? "Efficace" : "Inefficace")})";
            }
            else
            {
                LastVisualDiffText = "-";
            }

            LoopBreakerStatusText = cycle.LoopBreakerStatus ?? "OK (0/3)";
            if (LoopBreakerStatusText.Contains("Fuga", StringComparison.OrdinalIgnoreCase))
            {
                LoopBreakerStatusColor = "#F44747";
            }
            else if (LoopBreakerStatusText.Contains("Inefficace", StringComparison.OrdinalIgnoreCase))
            {
                LoopBreakerStatusColor = "#CE9178";
            }
            else
            {
                LoopBreakerStatusColor = "#4EC9B0";
            }

            DecisionSource = cycle.DecisionSource;
            DecisionSourceBadgeText = cycle.DecisionSource switch
            {
                "FastLoop" => "⚡ FAST-LOOP [0 TOKEN]",
                "LoopBreaker" => "🛡️ LOOP BREAKER",
                _ => "🧠 VLM SUPERVISOR"
            };
            DecisionSourceBadgeColor = cycle.DecisionSource switch
            {
                "FastLoop" => "#4EC9B0",
                "LoopBreaker" => "#F44747",
                _ => "#58A6FF"
            };

            if (cycle.Action != null)
            {
                LastActionType = FormatActionType(cycle.Action);
                LastActionExplanation = cycle.Action.Explanation;
                LastActionConfidence = cycle.Action.Confidence;
                LastGameState = cycle.Action.GameState;
            }

            RecentCycles.Insert(0, cycle);
            while (RecentCycles.Count > 50)
            {
                RecentCycles.RemoveAt(RecentCycles.Count - 1);
            }
        });
    }

    private void OnEngineActionExecuted(object? sender, IdleAutoGame.Core.Events.ActionExecutedEvent e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (e.Success) ActionsCount++;
            else ErrorsCount++;
        });
    }

    private void UpdateCommandStates()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(CanResume));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanEmergencyStop));
        OnPropertyChanged(nameof(IsPausedOrAlert));
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task RefreshForegroundCommand()
    {
        await _activeContext.RefreshForegroundStatusAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task StartAutomationAsync()
    {
        var settings = _configService.Current;
        var deviceSerial = (_activeContext.ActiveDevice.IsConnected && !string.IsNullOrWhiteSpace(_activeContext.ActiveDevice.Serial) && _activeContext.ActiveDevice.Serial != "None")
            ? _activeContext.ActiveDevice.Serial
            : settings.Device.DefaultDeviceSerial ?? _deviceService?.SelectedDevice?.Serial;

        if (string.IsNullOrWhiteSpace(deviceSerial) || deviceSerial == "None" || deviceSerial == "usb-default")
        {
            PauseReason = "No Android device selected. Please go to Devices tab and select a connected device.";
            return;
        }

        var deviceState = _deviceService?.SelectedDevice?.Serial == deviceSerial
            ? _deviceService.SelectedDevice.State
            : (_activeContext.ActiveDevice.Serial == deviceSerial ? _activeContext.ActiveDevice.State : DeviceState.Ready);

        var deviceName = _deviceService?.SelectedDevice?.Serial == deviceSerial
            ? _deviceService.SelectedDevice.DisplayName
            : (_activeContext.ActiveDevice.Serial == deviceSerial ? _activeContext.ActiveDevice.DisplayName : deviceSerial);

        if (deviceState is DeviceState.Unauthorized or DeviceState.Offline or DeviceState.Unreachable)
        {
            PauseReason = $"Cannot start: device '{deviceName}' is {deviceState}. Please resolve in Devices tab.";
            return;
        }

        ActiveDeviceSerial = deviceSerial;

        var gameId = !string.IsNullOrWhiteSpace(_activeContext.ActiveGame.GameId) && _activeContext.ActiveGame.GameId != "None"
            ? _activeContext.ActiveGame.GameId
            : (!string.IsNullOrWhiteSpace(settings.Games.DefaultGameId) ? settings.Games.DefaultGameId : "tap-titans-2");

        var modelId = !string.IsNullOrWhiteSpace(_activeContext.ActiveModel.ModelId) && _activeContext.ActiveModel.ModelId != "None"
            ? _activeContext.ActiveModel.ModelId
            : (!string.IsNullOrWhiteSpace(settings.Llm.SelectedModelId) ? settings.Llm.SelectedModelId : "llava-v1.6-7b-q4");

        ActiveGameId = gameId;
        var game = _gameRegistry.GetById(gameId);
        ActiveGameName = game?.Name ?? gameId;
        ActiveModelId = modelId;

        // Ensure local model is loaded and warmed up if using LLamaSharp
        if (_localProvider != null && _modelManager != null &&
            (settings.Llm.Provider.Equals("LLamaSharp", StringComparison.OrdinalIgnoreCase) ||
             settings.Llm.Provider.Equals("local", StringComparison.OrdinalIgnoreCase)))
        {
            var filePath = _modelManager.GetModelFilePath(modelId);
            if (File.Exists(filePath) && (!_localProvider.IsModelLoaded || !_localProvider.IsWarmedUp))
            {
                if (!EnableFastLoop)
                {
                    // Blocking warmup required when FastLoop is disabled (every cycle needs LLM)
                    AgentStateText = "WARMUP LLM";
                    AgentDetailText = $"Loading and pre-warming local model '{modelId}'...";
                    IsLlmWarmingUp = true;
                    try
                    {
                        if (!_localProvider.IsModelLoaded)
                        {
                            await _localProvider.LoadModelAsync(filePath, settings.Llm);
                        }
                        await _localProvider.WarmupAsync();
                        _modelManager.MarkModelInUse(modelId, true);
                    }
                    catch (Exception ex)
                    {
                        PauseReason = $"Model loading/warmup failed: {ex.Message}";
                        State = AutomationState.Error;
                        UpdateAgentDisplayState();
                        return;
                    }
                    finally
                    {
                        IsLlmWarmingUp = false;
                    }
                }
                else
                {
                    // Non-blocking background warmup when FastLoop is active: game starts immediately
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            if (!_localProvider.IsModelLoaded)
                            {
                                await _localProvider.LoadModelAsync(filePath, settings.Llm).ConfigureAwait(false);
                            }
                            await _localProvider.WarmupAsync().ConfigureAwait(false);
                            _modelManager.MarkModelInUse(modelId, true);
                        }
                        catch
                        {
                            // Background warmup is best-effort; supervisor will report if needed
                        }
                    });
                }
            }
        }

        // Apply policy
        var policy = _policyService.GetEffectivePolicy(gameId);
        AllowPremiumCurrency = policy.AllowPremiumCurrency;
        AllowCreditPurchases = policy.AllowCreditPurchases;
        PauseReason = null;

        RecentCycles.Clear();
        SelectedRecentCycle = null;
        CyclesCount = 0;
        ActionsCount = 0;
        ErrorsCount = 0;

        _activeContext.UpdateAgentState(AutomationState.Observing);
        try
        {
            await _engine.StartAsync(deviceSerial, gameId, modelId);
        }
        catch (Exception ex)
        {
            PauseReason = $"Cannot start agent: {ex.Message}";
            State = AutomationState.Error;
            UpdateAgentDisplayState();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task PauseAutomationAsync()
    {
        await _engine.PauseAsync("Automation paused by the user.");
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task ResumeAutomationAsync()
    {
        await _engine.ResumeAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task StopAutomationAsync()
    {
        try
        {
            await _engine.StopAsync();
        }
        catch (Exception ex)
        {
            PauseReason = $"Shutdown complete: {ex.Message}";
        }
        finally
        {
            CurrentPipelineStep = 0;
            OnPropertyChanged(nameof(IsStep1Active));
            OnPropertyChanged(nameof(IsStep2Active));
            OnPropertyChanged(nameof(IsStep3Active));
            OnPropertyChanged(nameof(IsStep4Active));
            OnPropertyChanged(nameof(IsStep5Active));
            UpdateCommandStates();
            UpdateAgentDisplayState();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task EmergencyStopAutomationAsync()
    {
        try
        {
            await _engine.EmergencyStopAsync();
        }
        catch (Exception ex)
        {
            PauseReason = $"Emergency shutdown complete: {ex.Message}";
        }
        finally
        {
            CurrentPipelineStep = 0;
            OnPropertyChanged(nameof(IsStep1Active));
            OnPropertyChanged(nameof(IsStep2Active));
            OnPropertyChanged(nameof(IsStep3Active));
            OnPropertyChanged(nameof(IsStep4Active));
            OnPropertyChanged(nameof(IsStep5Active));
            UpdateCommandStates();
            UpdateAgentDisplayState();
        }
    }

    [RelayCommand]
    public void OpenAiDecisionDetails()
    {
        if (_decisionWindow != null && _decisionWindow.IsVisible)
        {
            _decisionWindow.Activate();
            return;
        }

        _decisionWindow = new Views.AiDecisionDetailsWindow
        {
            DataContext = _aiDecisionDetailsVm
        };
        _decisionWindow.Closed += (_, _) => _decisionWindow = null;
        _decisionWindow.Show();
    }

    [RelayCommand]
    public void AddOverride()
    {
        if (string.IsNullOrWhiteSpace(NewOverrideText)) return;

        var ovr = new UserOverride
        {
            Text = NewOverrideText.Trim(),
            Scope = OverrideScope.Temporary,
            IsActive = true
        };

        _engine.AddOverride(ovr);
        ActiveOverrides.Add(ovr);
        NewOverrideText = string.Empty;
    }

    [RelayCommand]
    public void RemoveOverride(UserOverride ovr)
    {
        if (ovr == null) return;
        _engine.RemoveOverride(ovr.Id);
        ActiveOverrides.Remove(ovr);
    }

    private static string FormatActionType(GameAction action)
    {
        var p = action.Parameters;
        return action.Action switch
        {
            ActionType.Tap => (p.Count > 1) ? $"MultiTap ({p.Count}x)" : "Tap",
            ActionType.MultiTap => $"MultiTap ({p.Count}x @ {p.IntervalMs ?? 50}ms)",
            ActionType.DoubleTap => "DoubleTap",
            ActionType.LongPress => $"LongPress ({p.DurationMs ?? 1000}ms)",
            ActionType.Swipe => "Swipe",
            ActionType.Drag => $"Drag ({p.DurationMs ?? 1000}ms)",
            ActionType.Scroll => $"Scroll {p.Direction?.ToString() ?? "Down"}",
            ActionType.TextInput => $"TextInput: \"{p.Text}\"",
            ActionType.KeyPress => $"KeyPress: {p.KeyCode}",
            ActionType.KeySequence => $"KeySequence ({p.KeyCodes?.Count ?? 0} keys)",
            ActionType.Back => "Back",
            ActionType.Home => "Home",
            ActionType.Recents => "Recents",
            ActionType.VolumeUp => "VolumeUp",
            ActionType.VolumeDown => "VolumeDown",
            ActionType.Wait => $"Wait ({p.DurationMs ?? action.WaitAfterMs ?? 1000}ms)",
            ActionType.DoNothing => "DoNothing",
            _ => action.Action.ToString()
        };
    }
}
