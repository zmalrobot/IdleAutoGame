using IdleAutoGame.Core.Models;
using SkiaSharp;

namespace IdleAutoGame.Games.TapTitans2.Detection;

/// <summary>
/// Encapsulates visual assessment results for a Tap Titans 2 game frame.
/// </summary>
public sealed record TapTitans2ScreenAnalysis
{
    /// <summary>
    /// Gets a value indicating whether the frame could be successfully decoded and analyzed.
    /// </summary>
    public bool IsValid { get; init; }

    /// <summary>
    /// Gets a value indicating whether the native "Quit Game?" confirmation popup is visible.
    /// </summary>
    public bool IsQuitConfirmationDialog { get; init; }

    /// <summary>
    /// Gets a value indicating whether the bottom upgrade drawer (Sword Master, Heroes, Artifacts) is open.
    /// </summary>
    public bool IsDrawerOpen { get; init; }

    /// <summary>
    /// Gets a value indicating whether the orange/gold boss fight skull button is visible in the top right.
    /// </summary>
    public bool IsBossReady { get; init; }

    /// <summary>
    /// Gets a value indicating whether a blocking modal dialog or unrecognized non-game overlay is detected.
    /// </summary>
    public bool IsUnknownOrModal { get; init; }

    /// <summary>
    /// Gets the list of detected purchasable gold upgrade buttons in normalized coordinates (X, Y).
    /// </summary>
    public IReadOnlyList<(double X, double Y)> GoldUpgradeButtons { get; init; } = Array.Empty<(double X, double Y)>();

    /// <summary>
    /// Gets the average RGB color observed in the drawer region.
    /// </summary>
    public SKColor DrawerAverageColor { get; init; }

    /// <summary>
    /// Gets the average RGB color observed in the central arena region.
    /// </summary>
    public SKColor ArenaAverageColor { get; init; }

    /// <summary>
    /// Gets the average RGB color observed in the boss skull button region.
    /// </summary>
    public SKColor BossAverageColor { get; init; }
}

/// <summary>
/// Fast, language-agnostic computer vision detector for Tap Titans 2.
/// Evaluates raw screenshot frames to identify screen state, purchasable upgrade buttons,
/// and boss triggers in under 10ms using pixel color signatures and spatial geometry.
/// </summary>
public sealed class TapTitans2ScreenDetector
{
    /// <summary>
    /// Analyzes raw screenshot bytes.
    /// </summary>
    public TapTitans2ScreenAnalysis Analyze(byte[]? imageBytes)
    {
        if (imageBytes == null || imageBytes.Length == 0)
        {
            return new TapTitans2ScreenAnalysis { IsValid = false };
        }

        try
        {
            using var bmp = SKBitmap.Decode(imageBytes);
            if (bmp == null)
            {
                return new TapTitans2ScreenAnalysis { IsValid = false };
            }

            return Analyze(bmp);
        }
        catch
        {
            return new TapTitans2ScreenAnalysis { IsValid = false };
        }
    }

    /// <summary>
    /// Analyzes an existing <see cref="SKBitmap"/> frame.
    /// </summary>
    public TapTitans2ScreenAnalysis Analyze(SKBitmap bmp)
    {
        ArgumentNullException.ThrowIfNull(bmp);

        int w = bmp.Width;
        int h = bmp.Height;

        if (w <= 0 || h <= 0)
        {
            return new TapTitans2ScreenAnalysis { IsValid = false };
        }

        // 1. Analyze Central Arena Region: Y in [0.18 .. 0.55], X in [0.10 .. 0.90]
        int arenaXStart = (int)(w * 0.10);
        int arenaXEnd = (int)(w * 0.90);
        int arenaYStart = (int)(h * 0.18);
        int arenaYEnd = (int)(h * 0.55);
        var arenaAvg = SampleAverageColor(bmp, arenaXStart, arenaYStart, arenaXEnd, arenaYEnd, step: 8);

        // 2. Detect Native "Quit Game?" Dialog (Orange 'No' button on left, Cyan 'Yes' button on right)
        bool isQuitDialog = DetectQuitConfirmationDialog(bmp, w, h);

        // 3. Analyze Drawer Body Region: Y in [0.72 .. 0.86], X in [0.0 .. 1.0]
        // In combat arena, the floor ground is dark (R, G, B typically < 55).
        // When the upgrade drawer is open, this area is covered by the stone-gray drawer body (R, G, B in [55..98] with low chroma variance).
        int drawerBodyYStart = (int)(h * 0.72);
        int drawerBodyYEnd = (int)(h * 0.86);
        var drawerAvg = SampleAverageColor(bmp, 0, drawerBodyYStart, w, drawerBodyYEnd, step: 8);

        bool isDrawerOpen = !isQuitDialog &&
                            drawerAvg.Red >= 55 && drawerAvg.Red <= 98 &&
                            drawerAvg.Green >= 50 && drawerAvg.Green <= 95 &&
                            drawerAvg.Blue >= 45 && drawerAvg.Blue <= 90 &&
                            Math.Abs(drawerAvg.Red - drawerAvg.Green) < 20;

        // 4. Detect Purchasable Gold Upgrade Buttons: Column X in [0.75 .. 0.95], Y in [0.55 .. 0.92]
        var goldButtons = new List<(double X, double Y)>();
        if (isDrawerOpen)
        {
            int buttonsYStart = (int)(h * 0.55);
            int buttonsYEnd = (int)(h * 0.92);
            goldButtons.AddRange(DetectGoldUpgradeButtons(bmp, w, h, buttonsYStart, buttonsYEnd));
        }

        // 5. Analyze Boss Battle Skull Button: X in [0.82 .. 0.96], Y in [0.06 .. 0.14]
        int bossXStart = (int)(w * 0.82);
        int bossXEnd = (int)(w * 0.96);
        int bossYStart = (int)(h * 0.06);
        int bossYEnd = (int)(h * 0.14);
        var bossAvg = SampleAverageColor(bmp, bossXStart, bossYStart, bossXEnd, bossYEnd, step: 4);

        // Skull button has a vibrant warm orange/gold gradient (Red > 125, 80 < Green < 165, Blue < 90)
        bool isBossReady = !isQuitDialog && bossAvg.Red > 125 && bossAvg.Green > 80 && bossAvg.Green < 165 && bossAvg.Blue < 90;

        // 6. Unknown Overlay / Modal Dialog Check
        // Flagged if an unrecognized bright overlay covers the drawer region while neither drawer nor quit dialog is active
        bool isUnknownModal = !isQuitDialog && !isDrawerOpen && (drawerAvg.Red > 110 && drawerAvg.Green > 110);

        return new TapTitans2ScreenAnalysis
        {
            IsValid = true,
            IsQuitConfirmationDialog = isQuitDialog,
            IsDrawerOpen = isDrawerOpen,
            IsBossReady = isBossReady,
            IsUnknownOrModal = isUnknownModal,
            GoldUpgradeButtons = goldButtons.AsReadOnly(),
            DrawerAverageColor = drawerAvg,
            ArenaAverageColor = arenaAvg,
            BossAverageColor = bossAvg
        };
    }

    private static bool DetectQuitConfirmationDialog(SKBitmap bmp, int w, int h)
    {
        int yStart = (int)(h * 0.63);
        int yEnd = (int)(h * 0.68);
        int orangeXStart = (int)(w * 0.12);
        int orangeXEnd = (int)(w * 0.48);
        int cyanXStart = (int)(w * 0.53);
        int cyanXEnd = (int)(w * 0.88);

        int orangeCount = 0;
        int cyanCount = 0;
        int step = Math.Max(2, w / 250);

        for (int y = yStart; y <= yEnd; y += step)
        {
            for (int x = orangeXStart; x <= orangeXEnd; x += step)
            {
                var px = bmp.GetPixel(x, y);
                if (px.Red > 180 && px.Green > 90 && px.Green < 175 && px.Blue < 75)
                {
                    orangeCount++;
                }
            }

            for (int x = cyanXStart; x <= cyanXEnd; x += step)
            {
                var px = bmp.GetPixel(x, y);
                if (px.Red < 75 && px.Green > 135 && px.Blue > 175)
                {
                    cyanCount++;
                }
            }
        }

        return orangeCount >= 15 && cyanCount >= 15;
    }

    private static IReadOnlyList<(double X, double Y)> DetectGoldUpgradeButtons(SKBitmap bmp, int w, int h, int yStart, int yEnd)
    {
        int colXStart = (int)(w * 0.75);
        int colXEnd = (int)(w * 0.95);
        int colWidth = colXEnd - colXStart;
        int rowCount = yEnd - yStart;

        var goldCountPerRow = new int[rowCount];
        int colStep = 4;
        int rowStep = 2;

        for (int r = 0; r < rowCount; r += rowStep)
        {
            int y = yStart + r;
            int goldInRow = 0;

            for (int x = colXStart; x < colXEnd; x += colStep)
            {
                var color = bmp.GetPixel(x, y);
                // Gold gradient signature: vibrant high red and green, low blue
                if (color.Red > 185 && color.Green > 135 && color.Blue < 95)
                {
                    goldInRow++;
                }
            }

            int sampledCols = colWidth / colStep;
            if (sampledCols > 0 && (goldInRow * 100 / sampledCols) >= 20)
            {
                goldCountPerRow[r] = goldInRow;
                if (rowStep > 1 && r + 1 < rowCount)
                {
                    goldCountPerRow[r + 1] = goldInRow;
                }
            }
        }

        var buttons = new List<(double X, double Y)>();
        bool inButton = false;
        int startRow = 0;
        int gap = 0;
        const int maxGap = 8; // allow up to 8 non-gold rows to bridge text/icon overlays
        int minButtonHeight = 12;

        for (int r = 0; r < rowCount; r++)
        {
            bool hasGold = goldCountPerRow[r] > 0;
            if (hasGold)
            {
                if (!inButton)
                {
                    inButton = true;
                    startRow = r;
                }
                gap = 0;
            }
            else if (inButton)
            {
                gap++;
                if (gap > maxGap)
                {
                    inButton = false;
                    int endRow = r - gap;
                    if ((endRow - startRow) >= minButtonHeight)
                    {
                        int centerPixelY = yStart + (startRow + endRow) / 2;
                        int centerPixelX = (colXStart + colXEnd) / 2;
                        buttons.Add(((double)centerPixelX / w, (double)centerPixelY / h));
                    }
                }
            }
        }

        if (inButton)
        {
            int endRow = rowCount - gap;
            if ((endRow - startRow) >= minButtonHeight)
            {
                int centerPixelY = yStart + (startRow + endRow) / 2;
                int centerPixelX = (colXStart + colXEnd) / 2;
                buttons.Add(((double)centerPixelX / w, (double)centerPixelY / h));
            }
        }

        return buttons;
    }

    private static SKColor SampleAverageColor(SKBitmap bmp, int x0, int y0, int x1, int y1, int step)
    {
        x0 = Math.Clamp(x0, 0, bmp.Width - 1);
        x1 = Math.Clamp(x1, 0, bmp.Width - 1);
        y0 = Math.Clamp(y0, 0, bmp.Height - 1);
        y1 = Math.Clamp(y1, 0, bmp.Height - 1);

        if (x0 >= x1 || y0 >= y1) return SKColors.Black;

        long totalR = 0, totalG = 0, totalB = 0;
        int count = 0;

        for (int y = y0; y <= y1; y += step)
        {
            for (int x = x0; x <= x1; x += step)
            {
                var px = bmp.GetPixel(x, y);
                totalR += px.Red;
                totalG += px.Green;
                totalB += px.Blue;
                count++;
            }
        }

        if (count == 0) return SKColors.Black;

        return new SKColor((byte)(totalR / count), (byte)(totalG / count), (byte)(totalB / count));
    }
}
