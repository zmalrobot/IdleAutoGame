using IdleAutoGame.Core.Enums;

namespace IdleAutoGame.Core.Models;

/// <summary>
/// Encapsulates the outcome of a deterministic fast-loop evaluation cycle.
/// Indicates whether an immediate physical action should be executed (fast loop),
/// or whether control should yield to the multi-modal VLM supervisor (slow loop).
/// </summary>
public sealed record FastLoopResult
{
    /// <summary>
    /// Gets a value indicating whether the fast loop cannot confidently decide
    /// and requests supervision from the multi-modal LLM.
    /// </summary>
    public bool ShouldYieldToSupervisor { get; init; }

    /// <summary>
    /// Gets an explanation of the reasoning or the condition triggering supervisor fallback.
    /// </summary>
    public string? Reason { get; init; }

    /// <summary>
    /// Gets the deterministic action to execute immediately when <see cref="ShouldYieldToSupervisor"/> is false.
    /// </summary>
    public GameAction? Action { get; init; }

    /// <summary>
    /// Gets the classified high-level state assessment of the game frame.
    /// </summary>
    public GameStateAssessment StateAssessment { get; init; } = GameStateAssessment.Unknown;

    /// <summary>
    /// Creates a fast-loop execution decision with a concrete action.
    /// </summary>
    public static FastLoopResult Execute(GameAction action, GameStateAssessment state = GameStateAssessment.Normal) =>
        new()
        {
            ShouldYieldToSupervisor = false,
            Action = action,
            StateAssessment = state,
            Reason = action.Explanation
        };

    /// <summary>
    /// Creates a decision yielding execution to the VLM supervisor.
    /// </summary>
    public static FastLoopResult Yield(string reason, GameStateAssessment state = GameStateAssessment.Unknown) =>
        new()
        {
            ShouldYieldToSupervisor = true,
            Reason = reason,
            StateAssessment = state
        };
}

