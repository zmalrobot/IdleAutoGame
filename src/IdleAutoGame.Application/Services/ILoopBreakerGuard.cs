using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Models;

namespace IdleAutoGame.Application.Services;

/// <summary>
/// Monitors visual outcomes and action execution to detect stuck states and loops,
/// triggering automatic escape sequences when actions fail to produce visual changes.
/// </summary>
public interface ILoopBreakerGuard
{
    /// <summary>
    /// Gets the number of consecutive ineffective actions detected.
    /// </summary>
    int ConsecutiveIneffectiveActions { get; }

    /// <summary>
    /// Gets the consecutive ineffective actions threshold that triggers loop breaking.
    /// </summary>
    int IneffectiveThreshold { get; }

    /// <summary>
    /// Evaluates the visual outcome of an action by comparing pre- and post-action visual state.
    /// </summary>
    /// <param name="executedAction">The action that was executed.</param>
    /// <param name="visualDifferencePercentage">Visual difference percentage [0.0 - 100.0].</param>
    /// <param name="escapeAction">Output escape action if loop threshold is triggered.</param>
    /// <returns>True if loop breaker triggered an escape action; otherwise false.</returns>
    bool EvaluateOutcome(GameAction? executedAction, double visualDifferencePercentage, out GameAction? escapeAction);

    /// <summary>
    /// Resets the consecutive ineffective actions counter and internal state.
    /// </summary>
    void Reset();
}

