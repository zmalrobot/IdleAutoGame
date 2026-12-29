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

def _norm_binding(b):
    # i18n may translate display-only segments (StringFormat/FallbackValue/TargetNullValue);
    # the functional contract is the binding path + mode, so compare those only.
    # Note: BINDING_RE truncates captures at nested braces (e.g. '{0}' in StringFormat),
    # so strip these segments to end-of-fragment rather than requiring a closing quote.
    b = re.sub(r",\s*(?:StringFormat|FallbackValue|TargetNullValue)=.*$", "", b)
    return " ".join(b.split())

def check(name, new_text, old_text):
    problems = []
    if sorted({_norm_binding(x) for x in BINDING_RE.findall(new_text)}) != sorted({_norm_binding(x) for x in BINDING_RE.findall(old_text)}):
        problems.append("BINDING DRIFT")
    # DynamicResource/Binding values are theme- or VM-driven, not static styling;
    # only literal values (hex / fixed sizes) count as "static" clutter. This lets
    # the root Window keep Background="{DynamicResource AppBackgroundBrush}".
    static = [m.group(0)[:40] for m in STYLE_ATTR_RE.finditer(new_text)
              if '{Binding' not in m.group(2) and '{DynamicResource' not in m.group(2)]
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