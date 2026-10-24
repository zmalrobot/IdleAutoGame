using IdleAutoGame.Core.Models;

namespace IdleAutoGame.Core.Interfaces;

/// <summary>
/// Defines a deterministic fast-loop perception and decision strategy for a game module.
/// Operates directly on raw frame captures to execute low-latency actions (taps, bursts, upgrades)
/// without querying the LLM, and signals when to yield to the VLM supervisor.
/// </summary>
public interface IFastLoopGameStrategy
{
    /// <summary>
    /// Evaluates the current video frame and session memory to produce a fast-loop action
    /// or yield to the VLM supervisor.
    /// </summary>
    /// <param name="screenshot">The current screenshot frame captured from the device.</param>
    /// <param name="sessionState">The accumulated session memory and action history.</param>
    /// <returns>A <see cref="FastLoopResult"/> indicating the action or supervisor escalation.</returns>
    FastLoopResult EvaluateFrame(ScreenshotData screenshot, SessionState sessionState);

    /// <summary>
    /// Resets the internal state machine tracking (e.g. counters, sub-states) on session start or interruption.
    /// </summary>
    void Reset();
}

/// <summary>
/// Interface implemented by game definitions that provide a deterministic fast-loop strategy.
/// </summary>
public interface IFastLoopGameDefinition : IGameDefinition
{
    /// <summary>
    /// Creates or retrieves the fast-loop strategy instance for this game.
    /// </summary>
    IFastLoopGameStrategy CreateFastLoopStrategy();
}

