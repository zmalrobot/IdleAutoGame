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
    # Apply LABEL_MAP longest-key-first so short keys (e.g. "ATTIVO", "LATENZA")
    # cannot corrupt longer keys that contain them ("GIOCO ATTIVO", "LATENZA INFERENZA").
    for old, new in sorted(LABEL_MAP.items(), key=lambda kv: -len(kv[0])):
        src = src.replace(old, new)
    open(path, 'w', encoding='utf-8').write(src)
    print(f"migrated {path}")

if __name__ == "__main__":
    for p in sys.argv[1:]:
        migrate(p)