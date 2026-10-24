using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;

namespace IdleAutoGame.Application.Services;

/// <summary>
/// Authoritative loop breaker guard that monitors screen frame differencing
/// and automatically forces escape gestures (e.g. Android Back, center tap)
/// when actions fail to produce meaningful visual changes on the device.
/// </summary>
public sealed class LoopBreakerGuard : ILoopBreakerGuard
{
    private readonly int _ineffectiveThreshold;
    private readonly double _diffThresholdPercentage;
    private int _consecutiveIneffectiveActions;
    private readonly object _lock = new();

    /// <inheritdoc />
    public int ConsecutiveIneffectiveActions
    {
        get { lock (_lock) return _consecutiveIneffectiveActions; }
    }

    /// <inheritdoc />
    public int IneffectiveThreshold => _ineffectiveThreshold;

    /// <summary>
    /// Gets the visual change threshold percentage below which an action is considered ineffective.
    /// </summary>
    public double DifferenceThresholdPercentage => _diffThresholdPercentage;

    /// <summary>
    /// Initializes a new instance of <see cref="LoopBreakerGuard"/>.
    /// </summary>
    /// <param name="ineffectiveThreshold">Consecutive ineffective actions before triggering escape (default: 3).</param>
    /// <param name="diffThresholdPercentage">Minimum frame difference percentage required for success (default: 1.5%).</param>
    public LoopBreakerGuard(int ineffectiveThreshold = 3, double diffThresholdPercentage = 1.5)
    {
        _ineffectiveThreshold = Math.Max(1, ineffectiveThreshold);
        _diffThresholdPercentage = Math.Max(0.1, diffThresholdPercentage);
    }

    /// <inheritdoc />
    public bool EvaluateOutcome(GameAction? executedAction, double visualDifferencePercentage, out GameAction? escapeAction)
    {
        escapeAction = null;

        if (executedAction == null)
        {
            return false;
        }

        // Wait and DoNothing actions are passive by design; do not penalize them
        if (executedAction.Action is ActionType.Wait or ActionType.DoNothing)
        {
            return false;
        }

        lock (_lock)
        {
            if (visualDifferencePercentage < _diffThresholdPercentage)
            {
                _consecutiveIneffectiveActions++;

                if (_consecutiveIneffectiveActions >= _ineffectiveThreshold)
                {
                    // Escape action selection based on previous game state
                    bool wasInMenuOrDialog = executedAction.GameState is GameStateAssessment.Menu or GameStateAssessment.Dialog ||
                                            (executedAction.Parameters?.Target?.Contains("tab", StringComparison.OrdinalIgnoreCase) == true) ||
                                            (executedAction.Parameters?.Target?.Contains("menu", StringComparison.OrdinalIgnoreCase) == true) ||
                                            (executedAction.Parameters?.Target?.Contains("drawer", StringComparison.OrdinalIgnoreCase) == true);

                    if (wasInMenuOrDialog)
                    {
                        // Escape stuck drawer/dialog via Android BACK key
                        escapeAction = new GameAction
                        {
                            Action = ActionType.KeyPress,
                            Category = ActionCategory.Normal,
                            GameState = GameStateAssessment.Normal,
                            Confidence = 1.0,
                            Explanation = $"Loop Breaker triggered: {_consecutiveIneffectiveActions} consecutive actions were visually ineffective (diff {visualDifferencePercentage:F2}% < {_diffThresholdPercentage:F1}%). Dismissing stuck menu/dialog via Back key.",
                            Parameters = new ActionParameters
                            {
                                KeyCode = AndroidKeyCode.Back,
                                Target = "loop_breaker_back_escape"
                            },
                            WaitAfterMs = 400
                        };
                    }
                    else
                    {
                        // Reset to center safe combat arena
                        escapeAction = new GameAction
                        {
                            Action = ActionType.Tap,
                            Category = ActionCategory.Normal,
                            GameState = GameStateAssessment.Normal,
                            Confidence = 1.0,
                            Explanation = $"Loop Breaker triggered: {_consecutiveIneffectiveActions} consecutive actions were visually ineffective (diff {visualDifferencePercentage:F2}% < {_diffThresholdPercentage:F1}%). Resetting touch to safe combat arena.",
                            Parameters = new ActionParameters
                            {
                                X = 0.50,
                                Y = 0.40,
                                Target = "loop_breaker_arena_reset"
                            },
                            WaitAfterMs = 300
                        };
                    }

                    _consecutiveIneffectiveActions = 0;
                    return true;
                }
            }
            else
            {
                // Action caused noticeable visual change; reset counter
                _consecutiveIneffectiveActions = 0;
            }

            return false;
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        lock (_lock)
        {
            _consecutiveIneffectiveActions = 0;
        }
    }
}

