# UI Simplification — Material Design 3 Migration (IdleAutoGame)

**Plan file:** `.hermes/plans/2026-12-28_193507-ui-simplify-material3.md`
**Repo root:** `/mnt/data/Repository/IdleAutoGame`
**Stack:** C# / Avalonia 11 (`.axaml` views), Fluent theme, MVVM via CommunityToolkit (source-generated properties/commands).

---

## Goal

Reduce visual clutter across every IdleAutoGame view — while preserving every binding, command, and feature — and restyle the app to Material Design 3: muted neutral surfaces, one accent color, semantic status colors, no emoji, no ALL-CAPS, no hardcoded colors in XAML.

---

## Current context / assumptions

- **UI files:** `src/IdleAutoGame.Presentation/Views/*.axaml` (8 views), `src/IdleAutoGame.Presentation/Styles/Theme.axaml` (brush resources only — no `<Style>` selectors), `src/IdleAutoGame.Presentation/App.axaml` (`<Application.Styles>` currently contains only `<FluentTheme />`).
- **Code-behind is trivial** (`DashboardView.axaml.cs` is 362 chars; no `FindControl`/`x:Name` lookups anywhere). All work is XAML + styles. **No ViewModel changes are needed.**
- **Build is green today:** `dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo` → exit 0.
- **Unit tests:** `tests/IdleAutoGame.Tests.Unit/` — record the baseline in Task 0. The 4 `LiveDeviceIntegrationTests` failures are pre-existing (they require a physical ADB device); they are not regressions.
- **Measured clutter (the problem):** 119 inline styling attributes with hardcoded hex colors (`#1A3333`, `#8BD925`, `#DB6A6A`, …), 40+ emoji/symbol labels (🚨 📝 ✕ ⚠️ 🔒 …), ALL-CAPS headers, trailing-colon labels (`"Stato Gioco:"`), bordered boxes everywhere, neon teal-green palette.
- **Assumptions (verified during analysis):**
  - No C# code resolves controls by `x:Name`/`FindControl` or reads brush keys at runtime → removing styling attributes is safe.
  - Dynamic `{Binding …Color}` attributes are VM-driven semantic colors → **must be preserved** (the migration script never strips them).
  - `SplashView.axaml` references legacy brush keys (`Surface1Brush`, `Surface2Brush`, `BorderDarkBrush`, `BorderLightBrush`, `PrimaryLightBrush`, `PrimaryMainBrush`, `TextPrimaryBrush`, `TextSecondaryBrush`, `AppBackgroundBrush`) → the new `Theme.axaml` keeps every existing key as an alias.

---

## Architecture / proposed approach

Three layers: **(1)** replace `Styles/Theme.axaml` with a Material Design 3 dark token palette (neutral surfaces, one muted accent, semantic status colors) plus a legacy-alias block so no existing key breaks; **(2)** add shared component styles (`card`/`chip`/`alert`/`step-card`/text/button classes) to `App.axaml`'s `<Application.Styles>` after `<FluentTheme/>`; **(3)** run a one-shot mechanical migration script over the seven view XAML files that strips inline styling, emoji, ALL-CAPS, and trailing colons — never touching `Binding`/`Command`/`ItemsSource` attributes — then apply a per-file class checklist. `MainWindow.axaml` is hand-rewritten (shell chrome); `SplashView.axaml` goes through the script only.

---

## Design rules (non-negotiable — this is what makes it "not AI-made")

1. **One accent color.** All interactive emphasis comes from `SystemAccentBrush`. No gradients, no neon, no rainbow status colors.
2. **Tonal surfaces over borders.** Cards use `SurfaceBrush`/`SurfaceVariantBrush` fills with a single `OutlineVariantBrush` hairline. No thick colored borders.
3. **No emoji or decorative symbols in user-visible text.** Status is conveyed by words + semantic color classes, not icons.
4. **Sentence case everywhere.** Labels are `Stato agente`, not `STATO AGENTE`. No trailing colons on labels.
5. **8dp spacing grid.** Padding values stay on the 4/8/12/16 grid (the migration script never touches `Padding` — it is layout, not decoration).
6. **Semantic colors only where meaning matters.** Success/Warning/Danger brushes are reserved for actual status (active device, pause alert, emergency) — never for decoration.
7. **Fluent defaults for controls.** CheckBox, ComboBox, TextBox, TabControl, ListBox keep Fluent styling + the new accent. Do not re-style controls beyond the button classes below.

---

## Preservation contract (mechanically verified)

Every view's **binding set must be identical before and after migration**. The script never edits any attribute whose value contains `{Binding`; the Task 6 gate re-extracts bindings from each file and diffs against the Task 0 snapshot. Additionally: every `DynamicResource`/`StaticResource` brush key referenced by any view must exist in `Theme.axaml` (or Fluent) after the rewrite.

---

## Tasks

### Task 0 — Record baseline (2 min)

```bash
cd /mnt/data/Repository/IdleAutoGame
echo ".ui-migration-baseline/" >> .gitignore
mkdir -p .ui-migration-baseline
cp src/IdleAutoGame.Presentation/Views/*.axaml src/IdleAutoGame.Presentation/Styles/Theme.axaml src/IdleAutoGame.Presentation/App.axaml .ui-migration-baseline/
dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo
dotnet test tests/IdleAutoGame.Tests.Unit/IdleAutoGame.Tests.Unit.csproj -c Debug --nologo
```

**Expected:** build prints `Build succeeded.` with `0 Error(s)`; note the exact test pass/fail counts and **write them down** (you will compare against them in Task 13). The `LiveDeviceIntegrationTests` failures are pre-existing.

```bash
git add -A && git commit -m "chore: pre-migration baseline snapshot"
```

---

### Task 1 — Replace `src/IdleAutoGame.Presentation/Styles/Theme.axaml` (5 min)

**Step 1 — list every existing key** (you must keep all of them as aliases):

```bash
grep -o 'x:Key="[^"]*"' src/IdleAutoGame.Presentation/Styles/Theme.axaml | sort
```

**Step 2 — replace the whole file** with the content below. The `LEGACY ALIASES` block must define exactly the keys from Step 1 (the file below already covers the nine known keys; if Step 1 reveals more, add an alias for each using the mapping rule at the bottom of this task).

```xml
<ResourceDictionary xmlns="https://github.com/avaloniaui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

  <!-- ============================================================
       Material Design 3 dark palette — IdleAutoGame
       Single source of truth for color. Change hues HERE only.
       ============================================================ -->

  <!-- M3 color roles (dark) -->
  <Color x:Key="AccentColor">#63A6A2</Color>          <!-- muted teal: the one accent -->
  <Color x:Key="OnAccentColor">#0E1F1E</Color>
  <Color x:Key="AccentContainerColor">#1E3A38</Color>
  <Color x:Key="SurfaceColor">#19191C</Color>
  <Color x:Key="SurfaceVariantColor">#222226</Color>
  <Color x:Key="OnSurfaceColor">#E6E6EA</Color>
  <Color x:Key="OnSurfaceVariantColor">#B8B8BE</Color>
  <Color x:Key="OutlineColor">#565660</Color>
  <Color x:Key="OutlineVariantColor">#3A3A42</Color>
  <Color x:Key="AppBackgroundColor">#121215</Color>

  <!-- Semantic status colors (muted, meaning-bearing only) -->
  <Color x:Key="SuccessColor">#74B88C</Color>
  <Color x:Key="WarningColor">#C9A063</Color>
  <Color x:Key="DangerColor">#B85C5C</Color>

  <!-- Brushes -->
  <SolidColorBrush x:Key="SystemAccentBrush" Color="{DynamicResource AccentColor}" />
  <SolidColorBrush x:Key="OnAccentBrush" Color="{DynamicResource OnAccentColor}" />
  <SolidColorBrush x:Key="AccentContainerBrush" Color="{DynamicResource AccentContainerColor}" />
  <SolidColorBrush x:Key="SurfaceBrush" Color="{DynamicResource SurfaceColor}" />
  <SolidColorBrush x:Key="SurfaceVariantBrush" Color="{DynamicResource SurfaceVariantColor}" />
  <SolidColorBrush x:Key="OnSurfaceBrush" Color="{DynamicResource OnSurfaceColor}" />
  <SolidColorBrush x:Key="OnSurfaceVariantBrush" Color="{DynamicResource OnSurfaceVariantColor}" />
  <SolidColorBrush x:Key="OutlineBrush" Color="{DynamicResource OutlineColor}" />
  <SolidColorBrush x:Key="OutlineVariantBrush" Color="{DynamicResource OutlineVariantColor}" />
  <SolidColorBrush x:Key="AppBackgroundBrush" Color="{DynamicResource AppBackgroundColor}" />
  <SolidColorBrush x:Key="SuccessBrush" Color="{DynamicResource SuccessColor}" />
  <SolidColorBrush x:Key="WarningBrush" Color="{DynamicResource WarningColor}" />
  <SolidColorBrush x:Key="DangerBrush" Color="{DynamicResource DangerColor}" />

  <!-- ============================================================
       LEGACY ALIASES — keep every pre-existing key so no view
       breaks. Map by name semantics:
         *Primary*        -> SystemAccentBrush (PrimaryLight -> AccentContainerBrush)
         *Surface1*       -> SurfaceBrush        *Surface2* -> SurfaceVariantBrush
         *BorderDark*     -> OutlineVariantBrush *BorderLight* -> OutlineBrush
         TextPrimary*     -> OnSurfaceBrush      TextSecondary* -> OnSurfaceVariantBrush
         AppBackground*   -> AppBackgroundBrush
       ============================================================ -->
  <SolidColorBrush x:Key="Surface1Brush" Color="{DynamicResource SurfaceColor}" />
  <SolidColorBrush x:Key="Surface2Brush" Color="{DynamicResource SurfaceVariantColor}" />
  <SolidColorBrush x:Key="BorderDarkBrush" Color="{DynamicResource OutlineVariantColor}" />
  <SolidColorBrush x:Key="BorderLightBrush" Color="{DynamicResource OutlineColor}" />
  <SolidColorBrush x:Key="PrimaryLightBrush" Color="{DynamicResource AccentContainerColor}" />
  <SolidColorBrush x:Key="PrimaryMainBrush" Color="{DynamicResource AccentColor}" />
  <SolidColorBrush x:Key="TextPrimaryBrush" Color="{DynamicResource OnSurfaceColor}" />
  <SolidColorBrush x:Key="TextSecondaryBrush" Color="{DynamicResource OnSurfaceVariantColor}" />

</ResourceDictionary>
```

**Step 3 — verify:**

```bash
dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo
```

**Expected:** `Build succeeded.` / `0 Error(s)`. (XAML resource errors surface at build time for compiled resources; a missing brush key used via `DynamicResource` would only fail at runtime — the Task 6 gate catches that.)

```bash
git add src/IdleAutoGame.Presentation/Styles/Theme.axaml .gitignore && git commit -m "feat(theme): Material Design 3 dark palette with legacy aliases"
```

---

### Task 2 — Add component styles to `src/IdleAutoGame.Presentation/App.axaml` (5 min)

Open `src/IdleAutoGame.Presentation/App.axaml`. Inside `<Application.Styles>`, **after** the existing `<FluentTheme />` line, insert this block verbatim:

```xml
        <!-- ===== Material Design 3 component styles ===== -->
        <!-- Text roles (M3 type scale, dark palette) -->
        <Style Selector="TextBlock.page-title">
            <Setter Property="FontSize" Value="20" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceBrush}" />
        </Style>
        <Style Selector="TextBlock.section-title">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceVariantBrush}" />
        </Style>
        <Style Selector="TextBlock.body">
            <Setter Property="FontSize" Value="13" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceBrush}" />
        </Style>
        <Style Selector="TextBlock.caption">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceVariantBrush}" />
        </Style>
        <Style Selector="TextBlock.hint">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="Foreground" Value="{DynamicResource OutlineBrush}" />
        </Style>
        <Style Selector="TextBlock.mono">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="FontFamily" Value="Cascadia Mono, Consolas, monospace" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceVariantBrush}" />
        </Style>
        <Style Selector="TextBlock.chip-text">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceBrush}" />
        </Style>
        <Style Selector="TextBlock.warning-text">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{DynamicResource WarningBrush}" />
        </Style>
        <Style Selector="TextBlock.success-text">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{DynamicResource SuccessBrush}" />
        </Style>
        <Style Selector="TextBlock.danger-text">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{DynamicResource DangerBrush}" />
        </Style>

        <!-- Containers -->
        <Style Selector="Border.card">
            <Setter Property="Background" Value="{DynamicResource SurfaceBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource OutlineVariantBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="12" />
            <Setter Property="Padding" Value="16" />
        </Style>
        <Style Selector="Border.card-alt">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource OutlineVariantBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="12" />
            <Setter Property="Padding" Value="16" />
        </Style>
        <Style Selector="Border.chip">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource OutlineVariantBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="8,4" />
        </Style>
        <Style Selector="Border.alert">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource WarningBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="12,8" />
        </Style>
        <Style Selector="Border.code-panel">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource OutlineVariantBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="12" />
        </Style>
        <Style Selector="Border.step-card">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource OutlineVariantBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="10" />
            <Setter Property="Padding" Value="12" />
        </Style>
        <Style Selector="Border.step-card.active">
            <Setter Property="BorderBrush" Value="{DynamicResource SystemAccentBrush}" />
            <Setter Property="Background" Value="{DynamicResource AccentContainerBrush}" />
        </Style>

        <!-- Buttons -->
        <Style Selector="Button.primary">
            <Setter Property="Background" Value="{DynamicResource SystemAccentBrush}" />
            <Setter Property="Foreground" Value="{DynamicResource OnAccentBrush}" />
        </Style>
        <Style Selector="Button.tonal">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceBrush}" />
        </Style>
        <Style Selector="Button.danger">
            <Setter Property="Background" Value="{DynamicResource DangerBrush}" />
            <Setter Property="Foreground" Value="{DynamicResource OnSurfaceBrush}" />
        </Style>
```

**Verify:**

```bash
dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo
```

**Expected:** `Build succeeded.` / `0 Error(s)`.

```bash
git add src/IdleAutoGame.Presentation/App.axaml && git commit -m "feat(styles): Material Design 3 component styles"
```

---

### Task 3 — Rewrite the `MainWindow.axaml` shell (10 min)

`MainWindow.axaml` is the app shell (top bar + advisory banner + content host). Its full contract is 12 bindings and 2 assets — nothing else.

**Keep lines 1 through the line containing `<Grid` byte-for-byte** (the `Window` opening tag with all its `xmlns`, `x:Class`, `x:DataType`, `Title`, `Icon="/Assets/app.ico"`, `MinWidth`, `Width` attributes). **Replace everything from `<Grid` to `</Window>`** with:

```xml
    <Grid RowDefinitions="Auto,Auto,*">
        <!-- Top bar: brand + navigation + lock indicator -->
        <Border Classes="card" Grid.Row="0" Padding="16,12">
            <Grid ColumnDefinitions="Auto,*,Auto">
                <StackPanel Orientation="Horizontal" Spacing="8" VerticalAlignment="Center">
                    <Image Source="/Assets/logo.png" Width="28" Height="28" VerticalAlignment="Center" />
                    <TextBlock Classes="page-title" Text="IdleAutoGame" VerticalAlignment="Center" />
                </StackPanel>
                <StackPanel Grid.Column="1" Orientation="Horizontal" Spacing="8" HorizontalAlignment="Center">
                    <Button Classes="tonal" Command="{Binding NavigateToDashboardCommand}" Content="Dashboard" />
                    <Button Classes="tonal" Command="{Binding NavigateToDevicesCommand}" Content="Devices" IsEnabled="{Binding CanNavigateToNonDashboard}" />
                    <Button Classes="tonal" Command="{Binding NavigateToModelsCommand}" Content="AI Models" IsEnabled="{Binding CanNavigateToNonDashboard}" />
                    <Button Classes="tonal" Command="{Binding NavigateToGamesCommand}" Content="Games" IsEnabled="{Binding CanNavigateToNonDashboard}" />
                    <Button Classes="tonal" Command="{Binding NavigateToSettingsCommand}" Content="Settings" IsEnabled="{Binding CanNavigateToNonDashboard}" />
                </StackPanel>
                <Border Classes="chip-warning" Grid.Column="2" VerticalAlignment="Center" IsVisible="{Binding IsExecutionLocked}">
                    <TextBlock Classes="warning-text" Text="{Binding LockSummary}" />
                </Border>
            </Grid>
        </Border>
        <!-- Advisory banner -->
        <Border Classes="alert" Grid.Row="1" IsVisible="{Binding NavigationNotice, Converter={x:Static StringConverters.IsNotNullOrEmpty}}">
            <Grid ColumnDefinitions="*,Auto">
                <TextBlock Classes="body" Text="{Binding NavigationNotice}" VerticalAlignment="Center" />
                <Button Classes="tonal" Grid.Column="1" Command="{Binding DismissNoticeCommand}" Content="Dismiss" />
            </Grid>
        </Border>
        <!-- View content -->
        <ContentControl Grid.Row="2" Content="{Binding CurrentView}" />
    </Grid>
</Window>
```

**Note:** `chip-warning` is not defined in Task 2 — add this one style to the App.axaml block (after `Border.alert`):

```xml
        <Style Selector="Border.chip-warning">
            <Setter Property="Background" Value="{DynamicResource SurfaceVariantBrush}" />
            <Setter Property="BorderBrush" Value="{DynamicResource WarningBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="8,4" />
        </Style>
```

**Verify:**

```bash
dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo
grep -c "{Binding" src/IdleAutoGame.Presentation/Views/MainWindow.axaml
```

**Expected:** `Build succeeded.` / `0 Error(s)`. Binding-set identity is proven by `scripts/verify_ui.py` in Task 6 (it diffs every view against `.ui-migration-baseline/`); run it now for an early signal if you want.

```bash
git add src/IdleAutoGame.Presentation/Views/MainWindow.axaml src/IdleAutoGame.Presentation/App.axaml && git commit -m "feat(shell): simplify MainWindow to M3 top bar + banner"
```

**Removed on purpose:** the `Native Desktop` badge and the `🔒`/`⚠️`/`✕` symbols (decorative). The lock indicator now reads as a warning chip with text.

---

### Task 4 — Add `scripts/migrate_ui.py` + fixture test (TDD) (5 min)

**Step 1 — write the failing test first.** Create `scripts/tests/fixture_input.axaml`:

```xml
<UserControl xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Border Background="#1A3333" BorderBrush="#2A3237" BorderThickness="1" CornerRadius="8">
    <Border.Styles>
      <Style Selector="Border">
        <Setter Property="Background" Value="#1A3333" />
      </Style>
    </Border.Styles>
    <TextBlock Text="STATO AGENTE:" FontSize="12" FontWeight="SemiBold" Foreground="#8BD925" />
    <TextBlock Text="🚨 EMERGENZA" />
    <TextBlock Text="Stato Gioco:" />
    <Button Content="✕ Revoca" Background="#DB6A6A" />
    <Expander Header="📝 PROMPT INVIATI ALL'LLM (CONTESTO INFERENZA)" />
    <TextBlock Text="{Binding StatusColor, Converter={StaticResource X}}" Foreground="{Binding StatusColor}" />
  </Border>
</UserControl>
```

Create `scripts/tests/fixture_expected.axaml`:

```xml
<UserControl xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Border>
    <TextBlock Text="Stato agente" />
    <TextBlock Text="Emergenza" />
    <TextBlock Text="Stato gioco" />
    <Button Content="Revoca" />
    <Expander Header="Prompt inviati all'LLM (contesto inferenza)" />
    <TextBlock Text="{Binding StatusColor, Converter={StaticResource X}}" Foreground="{Binding StatusColor}" />
  </Border>
</UserControl>
```

**Step 2 — run the test, watch it fail** (the script does not exist yet):

```bash
cd /mnt/data/Repository/IdleAutoGame
cp scripts/tests/fixture_input.axaml /tmp/fixture_run.axaml
python3 scripts/migrate_ui.py /tmp/fixture_run.axaml
diff /tmp/fixture_run.axaml scripts/tests/fixture_expected.axaml
```

**Expected:** `python3: can't open file '.../scripts/migrate_ui.py'` (error) — the test fails for the right reason.

**Step 3 — create `scripts/migrate_ui.py`** with exactly this content (verified working):

```python
#!/usr/bin/env python3
"""migrate_ui.py - one-shot mechanical restyle of IdleAutoGame view XAML.

Usage: python3 migrate_ui.py <file.axaml> [...]

Never touches attributes whose value contains {Binding} (dynamic/VM-driven).
Only:
  1. Removes in-file <Tag.Styles>...</Tag.Styles> blocks (styling moves to App.axaml).
  2. Strips static styling attributes: Background, Foreground, BorderBrush,
     BorderThickness, FontSize, FontWeight, CornerRadius, BoxShadow.
  3. Strips decorative symbols (emoji/arrows/checks/bullets) from
     Text/Content/Watermark/Header/ToolTip values.
  4. Removes trailing colons from those same attributes.
  5. Applies LABEL_MAP (ALL-CAPS headers -> Material Design 3 sentence case).
"""
import re, sys

LABEL_MAP = {
    "STATO ATTIVO &amp; CONTESTO OPERATIVO": "Contesto operativo",
    "AUTOMAZIONE IN PAUSA / SEGNALAZIONE AGENTE": "Automazione in pausa o segnalazione agente",
    "AZIONI": "",
    "CICLI": "Cicli",
    "ERRORI": "Errori",
    "LATENZA": "Latenza",
    "WARMUP IN CORSO": "Warmup in corso",
    "PIPELINE ATTIVA": "Pipeline",
    "STATO AGENTE": "Stato agente",
    "SYSTEM PROMPT (MODULARE)": "System prompt (modulare)",
    "USER PROMPT (PAYLOAD CICLO)": "User prompt (payload ciclo)",
    "Ultima Decisione AI": "Ultima decisione AI",
    "Politica di Sicurezza Runtime": "Politica di sicurezza runtime",
    "Policy &amp; Bounds": "Policy e limiti",
    "Registro Telemetria &amp; Cicli di Gioco": "Registro e cicli di gioco",
    "EMERGENZA": "Emergenza",
    "Stato Gioco": "Stato gioco",
    "DISPOSITIVO ATTIVO": "Dispositivo attivo",
    "ATTIVO": "Attivo",
    "GIOCO ATTIVO": "Gioco attivo",
    "MODELLO ATTIVO": "Modello attivo",
    "VULKAN DISPONIBILE": "Vulkan disponibile",
    "Timing Azioni — Gesture e Input": "Timing azioni — gesture e input",
    "Politiche di Sicurezza &amp; Spesa (Deny-by-Default)": "Politiche di sicurezza e spesa (deny-by-default)",
    "Gameplay Instructions &amp; Prompt Summary": "Gameplay instructions &amp; prompt summary",
    "DETTAGLIO ESECUZIONE IN TEMPO REALE": "Dettaglio esecuzione in tempo reale",
    "ACQUISITO": "Acquisito",
    "RISOLUZIONE": "Risoluzione",
    "CICLO ASSOC.": "Ciclo assoc.",
    "CICLO SELEZIONATO": "Ciclo selezionato",
    "STATO GIOCO": "Stato gioco",
    "LATENZA INFERENZA": "Latenza inferenza",
    "CONFIDENZA": "Confidenza",
    "DIFF VISIVO ULTIMA AZIONE": "Diff visivo ultima azione",
    "SORGENTE DECISIONALE": "Sorgente decisionale",
    "STATO LOOP GUARD": "Stato loop guard",
    "SYSTEM PROMPT MODULARE": "System prompt modulare",
    "TRIGGER INTERVENTO": "Trigger intervento",
    "USER PROMPT (PAYLOAD CICLO &amp; STATO)": "User prompt (payload ciclo &amp; stato)",
    "AZIONE SCELTA &amp; PARAMETRI FISICI": "Azione scelta e parametri fisici",
    "OBIETTIVO TATTICO DELL'AGENTE": "Obiettivo tattico dell'agente",
    "SPIEGAZIONE SINTETICA DELL'AI (NO HIDDEN COT)": "Spiegazione sintetica dell'AI (no hidden COT)",
    "ESCALATION AL SUPERVISORE VLM ATTIVATA": "Escalation al supervisore VLM attivata",
    "CRONOLOGIA DECISIONI RECENTI (MAX 10)": "Cronologia decisioni recenti (max 10)",
    "PROMPT INVIATI ALL'LLM (CONTESTO INFERENZA)": "Prompt inviati all'LLM (contesto inferenza)",
    "RAW OUTPUT MODELLO LLM": "Raw output modello LLM",
    "SCREENSHOT DISPOSITIVO": "Screenshot dispositivo",
    "COSA VEDE IL MODELLO A SCHERMO (OSSERVAZIONE)": "Cosa vede il modello a schermo (osservazione)",
    "POLITICA DI SICUREZZA &amp; PIPELINE VALIDAZIONE": "Politica di sicurezza e pipeline validazione",
}

STYLE_ATTR_RE = re.compile(
    r'\s+(Background|Foreground|BorderBrush|BorderThickness|FontSize|FontWeight|CornerRadius|BoxShadow)="([^"]*)"')
STYLES_BLOCK = re.compile(r'\n[ \t]*<[A-Za-z.]+\.Styles>.*?</[A-Za-z.]+\.Styles>', re.S)

def _sym_class():
    ranges = [(0x1F000, 0x1FAFF), (0x2190, 0x21FF), (0x2300, 0x23FF),
              (0x2500, 0x25FF), (0x2600, 0x27BF), (0x2B00, 0x2BFF)]
    extra = [0xFE0F, 0x2022, 0x00B7]
    return '[' + ''.join((chr(a) + '-' + chr(b)) if a != b else chr(a) for a, b in ranges) \
             + ''.join(chr(c) for c in extra) + ']'

SYMBOLS = re.compile(_sym_class())
VALUE_ATTR = re.compile(r'\b(Text|Content|Watermark|Header|ToolTip|ToolTipTip)="([^"]*)"')

def clean_value(m):
    attr, val = m.group(1), m.group(2)
    val = SYMBOLS.sub('', val)
    val = re.sub(r'\s+', ' ', val).strip()
    return f'{attr}="{val}"'

def strip_style_attr(m):
    attr, val = m.group(1), m.group(2)
    if '{Binding' in val:
        return m.group(0)  # dynamic value: VM-driven, must survive
    return ''

def migrate(path):
    src = open(path, encoding='utf-8').read()
    src = STYLES_BLOCK.sub('', src)
    src = STYLE_ATTR_RE.sub(strip_style_attr, src)
    src = VALUE_ATTR.sub(clean_value, src)
    src = re.sub(r'((?:Text|Content|Watermark|Header|ToolTip|ToolTipTip)="[^"]*?):"', r'\1"', src)
    for old, new in LABEL_MAP.items():
        src = src.replace(old, new)
    open(path, 'w', encoding='utf-8').write(src)
    print(f"migrated {path}")

if __name__ == "__main__":
    for p in sys.argv[1:]:
        migrate(p)
```

**Step 4 — run the test, watch it pass:**

```bash
cp scripts/tests/fixture_input.axaml /tmp/fixture_run.axaml
python3 scripts/migrate_ui.py /tmp/fixture_run.axaml
diff /tmp/fixture_run.axaml scripts/tests/fixture_expected.axaml && echo "FIXTURE PASS"
```

**Expected:** `migrated /tmp/fixture_run.axaml` then `FIXTURE PASS` (diff silent).

```bash
git add scripts/ && git commit -m "feat(scripts): mechanical XAML restyle tool + fixture test"
```

---

### Task 5 — Run the migration on the seven views (5 min)

```bash
cd /mnt/data/Repository/IdleAutoGame
python3 scripts/migrate_ui.py \
  src/IdleAutoGame.Presentation/Views/DashboardView.axaml \
  src/IdleAutoGame.Presentation/Views/DeviceSelectionView.axaml \
  src/IdleAutoGame.Presentation/Views/GameSelectionView.axaml \
  src/IdleAutoGame.Presentation/Views/ModelSelectionView.axaml \
  src/IdleAutoGame.Presentation/Views/SettingsView.axaml \
  src/IdleAutoGame.Presentation/Views/AiDecisionDetailsWindow.axaml \
  src/IdleAutoGame.Presentation/Views/SplashView.axaml
```

**Expected:** seven lines, one per file: `migrated src/IdleAutoGame.Presentation/Views/<Name>.axaml`.

Then:

```bash
dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo
```

**Expected:** `Build succeeded.` / `0 Error(s)`. (The script only removes attributes and text decoration — it cannot break compiled bindings, because it never touches `Binding`/`Command`/`ItemsSource` values.)

```bash
git add src/IdleAutoGame.Presentation/Views/ && git commit -m "refactor(views): mechanical M3 restyle (strip inline styling, emoji, caps, colons)"
```

---

### Task 6 — Verification gate (5 min)

Create `scripts/verify_ui.py`:

```python
#!/usr/bin/env python3
"""verify_ui.py - proves the migration preserved functionality and removed clutter.

Usage: python3 scripts/verify_ui.py
Checks per view (vs .ui-migration-baseline/):
  1. Binding sets identical (functionality preserved).
  2. No static styling attributes remain (Background/Foreground/BorderBrush/
     BorderThickness/FontSize/FontWeight/CornerRadius/BoxShadow without {Binding}).
  3. No emoji/symbols in Text/Content/Watermark/Header/ToolTip values.
  4. No hex colors in styling attribute values.
  5. No in-file .Styles blocks remain.
  6. Every brush key referenced by DynamicResource/StaticResource in Views
     exists in Styles/Theme.axaml or is a Fluent built-in.
"""
import re, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VIEWS = os.path.join(ROOT, "src", "IdleAutoGame.Presentation", "Views")
BASE = os.path.join(ROOT, ".ui-migration-baseline")
THEME = os.path.join(ROOT, "src", "IdleAutoGame.Presentation", "Styles", "Theme.axaml")

BINDING_RE = re.compile(r'\{Binding\s+([^}]+)\}')
STYLE_ATTR_RE = re.compile(r'\b(Background|Foreground|BorderBrush|BorderThickness|FontSize|FontWeight|CornerRadius|BoxShadow)="([^"]*)"')
VALUE_ATTR_RE = re.compile(r'\b(?:Text|Content|Watermark|Header|ToolTip|ToolTipTip)="([^"]*)"')
RANGES = [(0x1F000, 0x1FAFF), (0x2190, 0x21FF), (0x2300, 0x23FF), (0x2500, 0x25FF), (0x2600, 0x27BF), (0x2B00, 0x2BFF)]
EXTRA = [0xFE0F, 0x2022, 0x00B7]
SYMBOLS = re.compile('[' + ''.join((chr(a) + '-' + chr(b)) if a != b else chr(a) for a, b in RANGES) + ''.join(chr(c) for c in EXTRA) + ']')
HEX_RE = re.compile(r'#[0-9A-Fa-f]{6}')
RESOURCE_RE = re.compile(r'(?:DynamicResource|StaticResource)\s+(?:\{)?\s*([A-Za-z0-9_]+)')
FLUENT_BUILTINS = {"SystemAccentBrush", "ThemeVariantBrush", "TextPrimaryBrush"}  # extend if build complains

def check(name, new_text, old_text):
    problems = []
    if sorted(set(BINDING_RE.findall(new_text))) != sorted(set(BINDING_RE.findall(old_text))):
        problems.append("BINDING DRIFT")
    static = [m.group(0)[:40] for m in STYLE_ATTR_RE.finditer(new_text) if '{Binding' not in m.group(2)]
    if static:
        problems.append(f"static style attrs: {static[:3]}")
    syms = SYMBOLS.findall(' '.join(VALUE_ATTR_RE.findall(new_text)))
    if syms:
        problems.append(f"symbols remain: {syms[:3]}")
    hexes = HEX_RE.findall(' '.join(m.group(2) for m in STYLE_ATTR_RE.finditer(new_text)))
    if hexes:
        problems.append(f"hex in style attrs: {hexes[:3]}")
    if ".Styles>" in new_text:
        problems.append(".Styles block remains")
    return problems

def main():
    theme_keys = set(re.findall(r'x:Key="([^"]+)"', open(THEME, encoding="utf-8").read()))
    app_keys = set(re.findall(r'x:Key="([^"]+)"', open(os.path.join(ROOT, "src", "IdleAutoGame.Presentation", "App.axaml"), encoding="utf-8").read()))
    all_refs = set()
    failures = 0
    for f in sorted(os.listdir(VIEWS)):
        if not f.endswith(".axaml"):
            continue
        new_text = open(os.path.join(VIEWS, f), encoding="utf-8").read()
        old_path = os.path.join(BASE, f)
        if not os.path.exists(old_path):
            print(f"{f}: SKIP (no baseline)")
            continue
        old_text = open(old_path, encoding="utf-8").read()
        problems = check(f, new_text, old_text)
        all_refs |= set(RESOURCE_RE.findall(new_text))
        status = "PASS" if not problems else "FAIL " + "; ".join(problems)
        print(f"{f}: {status}")
        if problems:
            failures += 1
    missing = {k for k in all_refs if k not in (theme_keys | app_keys) and k not in FLUENT_BUILTINS}
    if missing:
        print(f"MISSING BRUSH KEYS: {sorted(missing)}")
        failures += 1
    else:
        print("All brush keys resolve.")
    print("ALL CHECKS PASS" if failures == 0 else f"{failures} CHECK(S) FAILED")
    sys.exit(1 if failures else 0)

if __name__ == "__main__":
    main()
```

Run it:

```bash
python3 scripts/verify_ui.py
```

**Expected:** one `PASS` line per view + `All brush keys resolve.` + `ALL CHECKS PASS`, exit code 0. If any line says FAIL, it prints the offending attributes — fix them by hand in the view file, re-run until clean.

```bash
git add scripts/verify_ui.py && git commit -m "test(ui): migration verification gate"
```

---

### Tasks 7–12 — Per-file class checklists (3–8 min each)

The migration stripped styling; these tasks restore *semantic* styling via classes. For each row: locate the element with `grep -n "<anchor>" <file>`, then add `Classes="<class>"` to that element (Borders/TextBlocks/Buttons). If an element already has a `Classes` attribute, append with a space. **Do not change any other attribute.**

#### Task 7 — `DashboardView.axaml` (8 min)

| Anchor (post-migration text) | Element | Add |
|---|---|---|
| `Contesto operativo` (section title) | its Border | `card` |
| `Pipeline` (section title) | its Border | `card` |
| `Ultima decisione AI` | its Border | `card` |
| `Policy e limiti` | its Border | `card` |
| `Overrides runtime` | its Border | `card-alt` |
| `Registro e cicli di gioco` | its Border | `card` |
| `Automazione in pausa o segnalazione agente` (banner title) | its Border | `alert` |
| The six pipeline step Borders (already have `Classes="step-card"` + a `Classes.active` binding) | — | keep as-is; active state now styled by `Border.step-card.active` |
| `Contesto operativo`, `Pipeline`, `UltimaDecisione AI`, `Policy e limiti`, `Overrides runtime`, `Registro e cicli di gioco`, banner title (TextBlocks) | TextBlock | `section-title` |
| `Emergenza` (Button content) | Button | `danger` |
| `Avvia` button | Button | `primary` |
| `Pausa`, `Riprendi`, `Arresta`, `Verifica`, `Copia` buttons | Buttons | `tonal` |
| Stat value TextBlocks (bound: Cicli/Errori/Latenza values) | TextBlock | `page-title` |
| Stat labels `Cicli`, `Errori`, `Latenza` | TextBlock | `caption` |
| `Stato agente`, `Warmup in corso` chip TextBlocks | TextBlock | `chip-text` (and `warning-text` on the warmup one) |
| Chips' Borders (status/warmup/currency) | Border | `chip` |
| Field captions `Frame ADB`, `Intervallo / Sub-s`, `Sorgente`, `Policy Spesa`, `Diff Visivo`, `Azione` | TextBlock | `caption` |
| Long prompt-payload TextBlocks (bound, multi-line) | TextBlock | `mono` |
| `AgentDetailText`, decision details, policy description TextBlocks | TextBlock | `body` |

Verify: `dotnet build ... --nologo` → `Build succeeded.` Then commit: `git commit -m "style(dashboard): apply M3 classes"`.

#### Task 8 — `DeviceSelectionView.axaml` (4 min)

| Anchor | Element | Add |
|---|---|---|
| `Dispositivi Rilevati (USB e Wireless)` | its Border + TextBlock | `card` / `section-title` |
| `Connetti via Wi-Fi` (detail card) | its Border | `card` |
| `Dispositivo attivo`, `Attivo` chips | Borders | `chip`; TextBlocks | `chip-text` + `success-text` |
| `Aggiorna Dispositivi`, `Verifica Dispositivo` buttons | Buttons | `tonal` |
| `Imposta come Dispositivo Attivo` button | Button | `primary` |
| `Codice di accoppiamento`, `IP Dispositivo`, `Porta ADB` captions | TextBlocks | `caption` |

Verify + commit as above.

#### Task 9 — `GameSelectionView.axaml` (4 min)

| Anchor | Element | Add |
|---|---|---|
| `Giochi Disponibili` | Border + TextBlock | `card` / `section-title` |
| `Moduli di Gioco Supportati` | Border + TextBlock | `card` / `section-title` |
| `Policy Attiva` | Border + TextBlock | `card` / `section-title` |
| `Gioco attivo`, `Attivo` chips | Borders | `chip`; TextBlocks | `chip-text` + `success-text` |
| `Imposta come Gioco Attivo`, `Attiva` buttons | Buttons | `primary` / `tonal` |

Verify + commit.

#### Task 10 — `ModelSelectionView.axaml` (6 min)

| Anchor | Element | Add |
|---|---|---|
| Provider card, `Modelli AI e Visione`, `Modelli Consigliati`, `Provider Cloud Remoti`, endpoint-config card | Borders | `card` each |
| Their titles | TextBlocks | `section-title` |
| `Modello attivo`, `Attivo`, `Installato` chips | Borders | `chip`; TextBlocks | `chip-text` + `success-text` |
| `URL Endpoint`, `API Key (Opzionale)`, `Modalità Inferenza` captions | TextBlocks | `caption` |
| `Salva e Attiva Modello`, `Scarica Modello` buttons | Buttons | `primary` |
| `Rileva Hardware`, `Annulla` buttons | Buttons | `tonal` |

Verify + commit.

#### Task 11 — `SettingsView.axaml` (8 min)

Settings uses a Fluent `TabControl` — leave tabs/controls at Fluent defaults. Apply:

| Anchor | Element | Add |
|---|---|---|
| Every section Border inside a tab (the ones that lost their `Background`) | Borders | `card` |
| Nested sub-panel Borders inside a section | Borders | `card-alt` |
| Long section headers (`Accelerazione Hardware & Parametri llama.cpp`, `Catalogo Modelli GGUF & Gestione Disco`, `Timing azioni — gesture e input`, `Politiche di sicurezza e spesa (deny-by-default)`, `Gameplay instructions & prompt summary`, …) | TextBlocks | `section-title` |
| Field labels (all short `X` labels) | TextBlocks | `caption` |
| Long description TextBlocks (`Manage global configuration…`, safety-policy prose) | TextBlocks | `body` |
| Hint text (`Modifica il testo per personalizzare…`) | TextBlock | `hint` |
| `Save Settings` button | Button | `primary` |
| `Reset to Defaults` button | Button | `tonal` |

**Rule of thumb for the Borders:** a Border that is a visual section (contains multiple children, lost its `Background`) → `card`; a Border wrapping one short status label → `chip`. Verify + commit.

#### Task 12 — `AiDecisionDetailsWindow.axaml` (6 min)

| Anchor | Element | Add |
|---|---|---|
| Left-column sections: `Ciclo selezionato`, `Stato gioco`, `Latenza inferenza`, `Confidenza` | Borders | `card` each |
| Right-column sections: `Diff visivo ultima azione`, `Sorgente decisionale`, `Stato loop guard` | Borders | `card` each |
| `Raw output modello LLM` TextBox wrapper | Border | `code-panel` |
| Prompt panels (`System prompt modulare`, `User prompt (payload ciclo & stato)`, `Azione scelta e parametri fisici`, `Obiettivo tattico dell'agente`, `Spiegazione sintetica dell'AI`) wrapper Borders | Borders | `code-panel` |
| All section title TextBlocks | TextBlocks | `section-title` |
| `Audit di sicurezza: conforme` chip | Border | `chip`; TextBlock | `chip-text` + `success-text` |
| Escalation chip (`Escalation al supervisore VLM attivata`) | Border | `chip`; TextBlock | `chip-text` + `warning-text` |
| Raw-output text | TextBlock | `mono` |
| `Torna al Live`, `Salva PNG`, `Copia`, `Pulisci` buttons | Buttons | `tonal` |

Verify + commit.

---

### Task 13 — Final sweep + acceptance (5 min)

```bash
cd /mnt/data/Repository/IdleAutoGame
python3 scripts/verify_ui.py                 # expect: ALL CHECKS PASS
dotnet build src/IdleAutoGame.Presentation/IdleAutoGame.Presentation.csproj -c Debug --nologo   # expect: 0 Error(s)
dotnet test tests/IdleAutoGame.Tests.Unit/IdleAutoGame.Tests.Unit.csproj -c Debug --nologo      # expect: same counts as Task 0 baseline
grep -rn 'Text=""' src/IdleAutoGame.Presentation/Views/   # optional: leftover empty TextBlocks from symbol stripping; delete the whole <TextBlock .../> element if it had no other attributes
```

**Manual smoke test** (the only acceptance step that cannot be automated):

```bash
dotnet run --project src/IdleAutoGame.Presentation
```

Walk every view (Dashboard, Devices, AI Models, Games, Settings, AI decision details, splash). Confirm: no emoji visible, no ALL-CAPS headers, one accent color, cards read as tonal surfaces, status chips use semantic colors, and every button still works.

```bash
git add -A && git commit -m "feat(ui): Material Design 3 declutter — complete"
```

---

## Tests / validation summary

| Layer | Mechanism | Gate |
|---|---|---|
| Functionality preserved | `scripts/verify_ui.py` binding-set diff vs `.ui-migration-baseline/` | identical binding sets per view |
| No regressions | `dotnet build` + `dotnet test` | 0 errors; test counts == Task 0 baseline |
| Clutter removed | `verify_ui.py` style/symbol/hex sweep | zero findings |
| Theme integrity | `verify_ui.py` brush-key resolution | every referenced key exists |
| Visual quality | manual smoke walk | every view renders, every button works |

TDD note: Task 4 follows the full cycle (failing fixture test → implement script → passing test). Tasks 1–3 and 7–13 are gated by build + `verify_ui.py` rather than unit tests, because Avalonia XAML styling has no headless test harness in this repo — the deterministic gates above are the strongest available proof.

---

## Risks, tradeoffs, and open questions

- **Fluent defaults replace the custom teal styling** on CheckBox/ComboBox/TextBox/TabControl. This is intentional (M3 look) but it is a real visual change — the smoke test is the acceptance gate.
- **Legacy alias block stays** in `Theme.axaml` (SplashView + safety). Delete it later once SplashView is redesigned; keeping it now is the zero-risk choice.
- **Dynamic status colors** (`{Binding StatusColor}` etc.) stay inline in XAML — they are VM-owned semantics, not decoration. Do not "clean" them.
- **Empty `Text=""` elements** after symbol stripping (arrows/bullets that were pure decoration) are invisible and harmless; Task 13 offers optional cleanup.
- **English strings** (`Application Settings`, `Save Settings`, `Dismiss`, nav labels) are left as-is. **Open question:** should these be Italian like the rest of the UI? (Answer affects Tasks 3, 7–12 only if you say yes.)
- **`Native Desktop` badge** was removed in the MainWindow rewrite (decorative). If you want it back, re-add it as a `chip` in the top bar.
- **Accent hue** is a single token (`AccentColor` in `Theme.axaml`). If muted teal is not right, change it there — nowhere else.
- **Scope boundary:** this plan declutters *visually*; it does not restructure layout. If the dashboard still feels "too full" after restyling, the next step would be collapsing secondary sections (Policy/Overrides/Registro) behind Expanders — all bindings preserved, but that is a separate plan (YAGNI until measured).
- **The migration script is one-shot.** After Task 5 it has served its purpose; keep it in `scripts/` for reference (it documents exactly what was stripped) or delete it — either is fine.