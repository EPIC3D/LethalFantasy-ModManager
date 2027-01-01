"""Creates src/LFModManager/UI/mods/*.png from the logos in the mod repositories beside this one (they are only read).
Needs Microsoft Edge and Pillow."""
import subprocess, tempfile
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "src/LFModManager/UI/mods"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
SIZE = 192
# file name = the mod's Id in Catalog.cs. The 32 px drawings are the clearest ones at the size of a tile. A banner (600 x 180) has its picture in the left 180 x 180.
SOURCES = {
    "HandleWithCare": "LethalFantasy-HandleWithCare/docs/assets/handle_with_care_icon_32.svg",
    "Manabound": "LethalFantasy-Manabound/assets/manabound_icon_32.svg",
    "RealityCheck": "LethalFantasy-Comparator/docs/images/realitycheck_icon_32.svg",
    "LetItSnow": "LethalFantasy-LetItSnow/assets/letitsnow_icon_32.svg",
    "TTS": "LethalFantasy-TTS/docs/images/logo/lethalfantasy_tts_icon_32.svg",
    "Gamepad": "LethalFantasy-Gamepad/assets/gamepad_banner.svg",
    "VirtualReality": "LethalFantasy-VR/assets/virtualreality_banner.svg",
    "SimHubHaptics": "LethalFantasy-SimHub-Haptics/docs/images/logo/simhub_haptics_icon_32.svg",
}
SAVE_GUARD = '''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 160"><rect width="160" height="160" rx="32" fill="#191528"/><circle cx="80" cy="80" r="62" fill="#a78bfa" opacity=".1"/>
<path d="M44 34H104L126 56V118Q126 126 118 126H44Q36 126 36 118V42Q36 34 44 34Z" fill="#4c3f80" stroke="#a78bfa" stroke-width="4" stroke-linejoin="round"/>
<path d="M56 36H98V60H56Z" fill="#251e40"/><path d="M84 40H92V56H84Z" fill="#a78bfa"/><path d="M50 78H112V124H50Z" fill="#251e40"/>
<path d="M81 72L106 81V100Q105 120 81 131Q57 120 56 100V81Z" fill="#2ee0c4"/><path d="M69 100L78 109L94 91" fill="none" stroke="#0d3b34" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"/></svg>'''

MOD_MENU = '''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 160"><rect width="160" height="160" rx="32" fill="#191528"/><circle cx="80" cy="80" r="62" fill="#a78bfa" opacity=".1"/>
<path d="M30 46Q30 36 40 36H66Q74 36 76 44L78 50H120Q130 50 130 60V116Q130 126 120 126H40Q30 126 30 116Z" fill="#4c3f80" stroke="#a78bfa" stroke-width="4" stroke-linejoin="round"/>
<g stroke="#251e40" stroke-width="9" stroke-linecap="round"><path d="M48 70H112"/><path d="M48 89H112"/><path d="M48 108H112"/></g>
<g fill="#2ee0c4"><circle cx="94" cy="70" r="9"/><circle cx="64" cy="89" r="9"/><circle cx="104" cy="108" r="9"/></g></svg>'''

OUT.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
    own = Path(tmp) / "saveguard.svg"
    own.write_text(SAVE_GUARD, encoding="utf-8")
    files = {k: ROOT.parent / v for k, v in SOURCES.items()}
    files["SaveGuard"] = own
    files["ModMenu"] = Path(tmp) / "modmenu.svg"
    files["ModMenu"].write_text(MOD_MENU, encoding="utf-8")
    files["Manager"] = ROOT / "docs/images/modmanager_icon_160.svg"
    cells = ""
    for name, f in files.items():
        if not f.is_file(): raise SystemExit(f"missing: {f}")
        banner = "banner" in f.name
        size = f"height:{SIZE}px" if banner else f"width:{SIZE}px;height:{SIZE}px"
        cells += f'<div style="float:left;width:{SIZE}px;height:{SIZE}px;overflow:hidden;border-radius:{SIZE // 5}px"><img style="display:block;max-width:none;{size}" src="{f.as_uri()}"></div>'
    page = Path(tmp) / "icons.html"
    width = SIZE * len(files)
    page.write_text(f'<body style="margin:0;background:transparent"><div style="width:{width}px">{cells}</div>', encoding="utf-8")
    shot = Path(tmp) / "all.png"
    subprocess.run([EDGE, "--headless", "--disable-gpu", "--hide-scrollbars", "--allow-file-access-from-files", "--default-background-color=00000000",
                    f"--user-data-dir={tmp}/edge", f"--window-size={width},400", f"--screenshot={shot}", page.as_uri()], check=True, capture_output=True, timeout=40)
    with Image.open(shot) as im:
        for n, name in enumerate(files):
            im.convert("RGBA").crop((n * SIZE, 0, (n + 1) * SIZE, SIZE)).quantize(256, method=Image.Quantize.FASTOCTREE).save(OUT / f"{name}.png", optimize=True)
            print(name, (OUT / f"{name}.png").stat().st_size)
