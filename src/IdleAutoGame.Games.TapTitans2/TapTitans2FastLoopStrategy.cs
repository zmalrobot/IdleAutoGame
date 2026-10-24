using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Games.TapTitans2.Detection;

namespace IdleAutoGame.Games.TapTitans2;

/// <summary>
/// Deterministic fast-loop controller for Tap Titans 2.
/// Implements sub-second autonomous farming, cyclic skill activation, periodic upgrade shopping,
/// and boss triggering without LLM inference, yielding to the VLM supervisor only for unknown screens or stalls.
/// </summary>
public sealed class TapTitans2FastLoopStrategy : IFastLoopGameStrategy
{
    private readonly TapTitans2ScreenDetector _detector;
    private int _combatBurstCount;
    private int _currentTab; // 0 = Sword Master, 1 = Heroes
    private int _checkedTabsInCurrentDrawerSession;

    /// <summary>
    /// Gets or sets the number of combat bursts to execute before performing a periodic upgrade check.
    /// Defaults to 5 (e.g. ~15-20 seconds of combat).
    /// </summary>
    public int CombatBurstsBeforeUpgradeCheck { get; set; } = 5;

    public TapTitans2FastLoopStrategy(TapTitans2ScreenDetector? detector = null)
    {
        _detector = detector ?? new TapTitans2ScreenDetector();
    }

    /// <inheritdoc />
    public void Reset()
    {
        _combatBurstCount = 0;
        _currentTab = 0;
        _checkedTabsInCurrentDrawerSession = 0;
    }

    /// <inheritdoc />
    public FastLoopResult EvaluateFrame(ScreenshotData screenshot, SessionState sessionState)
    {
        ArgumentNullException.ThrowIfNull(screenshot);

        var analysis = _detector.Analyze(screenshot.ImageBytes);
        if (!analysis.IsValid)
        {
            return FastLoopResult.Yield("Failed to decode screenshot frame for deterministic CV evaluation.", GameStateAssessment.Unknown);
        }

        // 1. Handle native "Quit Game?" confirmation dialog: Tap "No" button at (0.295, 0.656) to safely dismiss it
        if (analysis.IsQuitConfirmationDialog)
        {
            return FastLoopResult.Execute(
                new GameAction
                {
                    Action = ActionType.Tap,
                    Parameters = new ActionParameters
                    {
                        X = 0.295,
                        Y = 0.656,
                        Target = "DismissQuitDialogNoButton"
                    },
                    Explanation = "Dismiss Quit Game popup by tapping orange 'No' button",
                    GameState = GameStateAssessment.Dialog,
                    Confidence = 0.99
                },
                GameStateAssessment.Dialog);
        }

        // 2. Handle unrecognized modal dialogs / windows / unknown overlays
        if (analysis.IsUnknownOrModal)
        {
            // Escalate immediately to VLM supervisor on GPU without sending blind Back keys that open Quit Game
            return FastLoopResult.Yield("Unrecognized overlay or modal window detected: Yielding to VLM supervisor on GPU.", GameStateAssessment.Dialog);
        }

        // 3. Drawer Open State: Shopping / Upgrade Cycle
        if (analysis.IsDrawerOpen)
        {
            _combatBurstCount = 0;

            // If purchasable gold upgrades exist on the screen, buy them
            if (analysis.GoldUpgradeButtons.Count > 0)
            {
                var targetBtn = analysis.GoldUpgradeButtons[0];
                return FastLoopResult.Execute(
                    new GameAction
                    {
                        Action = ActionType.Tap,
                        Parameters = new ActionParameters { X = targetBtn.X, Y = targetBtn.Y, Target = "GoldUpgradeButton" },
                        Explanation = $"Buy purchasable upgrade at ({targetBtn.X:F2}, {targetBtn.Y:F2})",
                        GameState = GameStateAssessment.Menu,
                        Confidence = 0.95
                    },
                    GameStateAssessment.Menu);
            }

            // No gold upgrades found on the current tab
            if (_currentTab == 0 && _checkedTabsInCurrentDrawerSession == 0)
            {
                // Switch to Heroes tab (Tab 1)
                _currentTab = 1;
                _checkedTabsInCurrentDrawerSession = 1;
                return FastLoopResult.Execute(
                    new GameAction
                    {
                        Action = ActionType.Tap,
                        Parameters = new ActionParameters { X = 0.25, Y = 0.93, Target = "HeroesTab" },
                        Explanation = "Switch to Heroes Upgrades Tab (Tab 1)",
                        GameState = GameStateAssessment.Menu,
                        Confidence = 0.95
                    },
                    GameStateAssessment.Menu);
            }

            // Both tabs checked or gold exhausted: close drawer by re-tapping active tab
            double activeTabX = _currentTab == 1 ? 0.25 : 0.08;
            string activeTabName = _currentTab == 1 ? "HeroesTab" : "SwordMasterTab";
            _currentTab = 0;
            _checkedTabsInCurrentDrawerSession = 0;
            return FastLoopResult.Execute(
                new GameAction
                {
                    Action = ActionType.Tap,
                    Parameters = new ActionParameters
                    {
                        X = activeTabX,
                        Y = 0.95,
                        Target = activeTabName
                    },
                    Explanation = $"Upgrades shopping completed: Close drawer by re-tapping active {activeTabName}",
                    GameState = GameStateAssessment.Menu,
                    Confidence = 0.95
                },
                GameStateAssessment.Menu);
        }

        // 4. Combat Arena State (Drawer is closed)
        _checkedTabsInCurrentDrawerSession = 0;

        // If boss fight skull button is visible in top right, trigger it immediately
        if (analysis.IsBossReady)
        {
            return FastLoopResult.Execute(
                new GameAction
                {
                    Action = ActionType.Tap,
                    Parameters = new ActionParameters { X = 0.89, Y = 0.10, Target = "BossBattleSkullButton" },
                    Explanation = "Tap Boss Skull Button to initiate boss encounter",
                    GameState = GameStateAssessment.BossFight,
                    Confidence = 0.95
                },
                GameStateAssessment.BossFight);
        }

        _combatBurstCount++;

        // Periodic upgrade check
        if (_combatBurstCount >= CombatBurstsBeforeUpgradeCheck)
        {
            _combatBurstCount = 0;
            _currentTab = 0;
            return FastLoopResult.Execute(
                new GameAction
                {
                    Action = ActionType.Tap,
                    Parameters = new ActionParameters { X = 0.08, Y = 0.93, Target = "SwordMasterTab" },
                    Explanation = "Periodic upgrade check: Open Sword Master Tab (Tab 0)",
                    GameState = GameStateAssessment.Menu,
                    Confidence = 0.95
                },
                GameStateAssessment.Menu);
        }

        // Standard Combat Arena Tap Burst
        return FastLoopResult.Execute(
            new GameAction
            {
                Action = ActionType.MultiTap,
                Parameters = new ActionParameters
                {
                    X = 0.50,
                    Y = 0.42,
                    Count = 6,
                    IntervalMs = 35,
                    Target = "CombatTitanArena"
                },
                Explanation = $"Combat Sword Master multi-tap burst ({_combatBurstCount}/{CombatBurstsBeforeUpgradeCheck})",
                GameState = GameStateAssessment.Normal,
                Confidence = 0.95
            },
            GameStateAssessment.Normal);
    }
}
