"""Creates docs/images (SVG, social PNG), src/LFModManager/app.ico and UI/logo.png. Needs Microsoft Edge and Pillow."""
import subprocess, sys, tempfile
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "docs/images"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
FONT = 'font-family="Segoe UI,Inter,Helvetica,Arial,sans-serif"'
STYLE = ("<style>.bg{fill:#191528}.g1{fill:#a78bfa;opacity:.08}.g2{fill:#a78bfa;opacity:.13}.fl{fill:#272140}.fe{fill:none;stroke:#3d3558;stroke-width:1.6;stroke-linecap:round}"
         ".in{fill:#0c0d18}.ir{fill:#4c3f80}.id{fill:#251e40}.il{fill:#6653a8}.wd{fill:#30274f}.w2{fill:#282043}.bs{fill:none;stroke:#a78bfa;stroke-width:1.6;stroke-linejoin:round}.bl{fill:none;stroke:#6250a0;stroke-width:1.3;stroke-linecap:round}"
         ".rv{fill:#c4b5fd}"
         ".s1{fill:#f59e0b}.s2{fill:#fcd34d}.s3{fill:none;stroke:#b45309;stroke-width:1.3}.ck{fill:none;stroke:#5b2c06;stroke-width:5;stroke-linecap:round;stroke-linejoin:round}"
         ".tr{fill:none;stroke:#8f86ad;stroke-width:1.4;stroke-linecap:round;stroke-dasharray:1 4}.st{fill:#fff}"
         ".t1{fill:#f5f3ff}.t2{fill:#a78bfa}.t3{fill:#a9a3b5}.t4{fill:#777088}</style>")


def seal(x, y, r, check=5.0):
    """Wax seal with a tick; 12 soft scallops."""
    import math
    pts = [(math.cos(i * math.pi / 12), math.sin(i * math.pi / 12)) for i in range(24)]
    d = "M" + " ".join(f"{px * r * (1 if i % 2 else .88):.1f} {py * r * (1 if i % 2 else .88):.1f}" + ("L" if i < 23 else "Z") for i, (px, py) in enumerate(pts))
    k = r / 18
    return (f'<g transform="translate({x},{y})"><path class="s1" stroke="#f59e0b" stroke-width="{2.4 * k:.1f}" stroke-linejoin="round" d="{d}"/><circle class="s2" r="{12.6 * k:.1f}"/>'
            f'<circle class="s3" r="{12.6 * k:.1f}"/><path class="ck" style="stroke-width:{check * k:.1f}" d="M{-6 * k:.1f} {.5 * k:.1f}L{-1.6 * k:.1f} {5 * k:.1f}L{6.4 * k:.1f} {-4.6 * k:.1f}"/></g>')


STAR = '<path class="st" transform="translate({},{}) scale({})" d="M0-5L1.2-1.2L5 0L1.2 1.2L0 5L-1.2 1.2L-5 0L-1.2-1.2Z"/>'

# the mods, each in its own color: heart, snowflake, pad diamond, speech bubble, potion drop
MODS = '''<path class="tr" d="M32 18V40M50 8V28"/>
<path fill="#fb7185" transform="translate(32,58) scale(.48)" d="M0 16C-22 2-24-12-13-17C-6-19-2-15 0-10C2-15 6-19 13-17C24-12 22 2 0 16Z"/>
<path fill="none" stroke="#e0f2fe" stroke-width="2.2" stroke-linecap="round" transform="translate(49,42) scale(.9)" d="M0-8V8M-7-4L7 4M-7 4L7-4M-2.4-6.4L0-4L2.4-6.4M-2.4 6.4L0 4L2.4 6.4"/>
<path fill="#a3e635" d="M54 62L63 73L54 84L45 73Z"/><path fill="#fff" opacity=".4" d="M54 65L60 73H48Z"/>
<path fill="#f472b6" d="M69 50H85Q88 50 88 53V62Q88 65 85 65H78L73 70V65H69Q66 65 66 62V53Q66 50 69 50Z"/><path fill="none" stroke="#fff" stroke-width="1.8" stroke-linecap="round" d="M71 57.500V58M75 55V60.500M79 53.500V62M83 56V59.500"/>
<path fill="#2ee0c4" d="M24 72L16 84H22L19 94L30 80H24L28 72Z"/><path fill="#60a5fa" d="M80 74Q88 84 80 89Q72 84 80 74Z"/>
<path class="tr" d="M108 14V32"/><path fill="none" stroke="#c4b5fd" stroke-width="2.4" d="M94 44Q94 36 108 36Q122 36 122 44"/><rect x="93" y="41" width="30" height="15" rx="5" fill="#fb923c"/><path fill="#191528" d="M98 45H118Q119 45 119 46V50Q119 52 117 52H112L108 48.500L104 52H99Q97 52 97 50V46Q97 45 98 45Z"/>
<g transform="rotate(14 112 76)"><rect x="102" y="70" width="22" height="12" rx="2" fill="#38bdf8"/><path stroke="#0c2a4d" stroke-width="1.600" d="M106 70V75M110 70V77M114 70V75M118 70V77"/></g>'''
# the chest from the game, open: lid behind, then the mods, then the box
BACK = '''<path class="ir" d="M22 90L13 52L19 38L32 30H112L125 38L131 52L122 90Z"/><path class="il" d="M22 34L32 27H44L46 33H24ZM62 33L64 26H80L82 33ZM98 33L100 27H112L122 34Z"/>
<path class="id" d="M31 86L24 54L28 44L37 38H107L116 44L120 54L113 86Z"/><path class="bs" d="M22 90L13 52L19 38L32 30H112L125 38L131 52L122 90"/>
<path class="il" d="M65 29H79L84 34V42L79 47H65L60 42V34Z"/><path class="in" d="M72 32.500A3 3 0 0 1 73.800 38L74.600 43H69.400L70.200 38A3 3 0 0 1 72 32.500Z"/>
<path class="in" d="M12 96L22 87H122L132 96Z"/>'''
BOX = '''<path class="ir" d="M10 95H134L122 143H22Z"/><path class="wd" d="M22.500 105H121.500L113.500 135H30.500Z"/><path class="w2" d="M41 105H58L60 135H45.500ZM86 105H103.500L98.500 135H84Z"/>
<path class="bl" d="M41 105L45.500 135M58 105L60 135M86 105L84 135M103.500 105L98.500 135M31 118L36 119.500M107 126L111 125"/><path class="il" d="M10 95H134L132.800 99.500H11.200Z"/>
<path class="bs" d="M10 95H134L122 143H22Z"/><g class="rv"><circle cx="19" cy="103" r="1.400"/><circle cx="125" cy="103" r="1.400"/><circle cx="26.500" cy="138.500" r="1.400"/><circle cx="117.500" cy="138.500" r="1.400"/></g>'''
SCENE = '<g transform="translate(8,0)">' + ('<circle class="g1" cx="72" cy="86" r="76"/><circle class="g2" cx="72" cy="92" r="52"/><path class="fl" d="M-40 138Q40 134 80 137T220 136V190H-20Z"/><path class="fe" d="M-40 138Q40 134 80 137T220 136"/>'
         + BACK + MODS + BOX + seal(72, 117, 19) + STAR.format(12, 34, .8) + STAR.format(140, 30, .8) + STAR.format(142, 118, .55)) + '</g>'


def svg(w, h, body, defs=""):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">\n{STYLE}\n{defs}{body}\n</svg>\n'


def title(x, y, size, small):
    return (f'<text class="t3" x="{x + 2}" y="{y - size * .92:.0f}" {FONT} font-size="{small}" letter-spacing="{small * .23:.0f}">LETHALFANTASY</text>'
            f'<text x="{x}" y="{y}" {FONT} font-size="{size}" font-weight="500" letter-spacing="-0.5"><tspan class="t1">Mod </tspan><tspan class="t2">Manager</tspan></text>')


clip = lambda w, h, r, i: f'<defs><clipPath id="{i}"><rect width="{w}" height="{h}" rx="{r}"/></clipPath></defs>\n'
files = {
    "modmanager_icon_160.svg": svg(160, 160, f'<rect class="bg" width="160" height="160" rx="32"/>\n<g clip-path="url(#mm-i)">{SCENE}</g>', clip(160, 160, 32, "mm-i")),
    "modmanager_icon_32.svg": svg(32, 32, '<rect class="bg" width="32" height="32" rx="7"/><g transform="scale(.2)"><g clip-path="url(#mm-32)">'
        '<path class="ir" d="M22 78L10 38L22 16H138L150 38L138 78Z"/><path class="id" d="M34 78L25 42L32 28H128L135 42L126 78Z"/>'
        '<path fill="#fb7185" transform="translate(46,58) scale(.9)" d="M0 16C-22 2-24-12-13-17C-6-19-2-15 0-10C2-15 6-19 13-17C24-12 22 2 0 16Z"/><path fill="#a3e635" d="M81 32L95 52L81 72L67 52Z"/>'
        '<path fill="none" stroke="#e0f2fe" stroke-width="7" stroke-linecap="round" d="M117 34V70M101.400 43L132.600 61M101.400 61L132.600 43"/>'
        '<path class="ir" d="M4 76H156L140 150H20Z"/><path class="wd" d="M24 94H136L126 136H34Z"/><path class="bl" style="stroke-width:4" d="M44 96L49 134M116 96L111 134"/><path class="bs" style="stroke-width:6" d="M4 76H156L140 150H20Z"/>'
        + seal(80, 114, 33, 5.6) + '</g></g>', clip(160, 160, 35, "mm-32")),
    "modmanager_icon_16.svg": svg(16, 16, '<rect class="bg" width="16" height="16" rx="4"/><g transform="scale(.1)"><path class="wd" d="M12 78L20 40L44 18H116L140 40L148 78V142H12Z"/>'
        '<path fill="none" stroke="#9277ee" stroke-width="16" stroke-linejoin="round" d="M16 78L24 42L46 22H114L136 42L144 78V138H16ZM16 78H144"/>' + seal(80, 84, 44, 6.4) + '</g>'),
    "modmanager_banner.svg": svg(600, 180, '<rect class="bg" width="600" height="180" rx="16"/>\n<g clip-path="url(#mm-b)"><g transform="translate(14,14)">' + SCENE + '</g></g>\n'
        '<path fill="#191528" d="M182 0H584Q600 0 600 16V164Q600 180 584 180H182Z"/>'
        + title(196, 106, 48, 13) + f'<text class="t3" x="198" y="136" {FONT} font-size="15">Signed, sealed, installed</text>', clip(600, 180, 16, "mm-b")),
    "modmanager_social.svg": svg(1280, 640, '<rect class="bg" width="1280" height="640"/><g clip-path="url(#mm-s)"><g transform="translate(40,70) scale(3.35)">' + SCENE + '</g></g><rect x="450" width="127" height="640" fill="url(#mm-f)"/>'
        + title(612, 290, 92, 22) + f'<text class="t1" x="616" y="350" {FONT} font-size="30">Signed, sealed, installed.</text><text class="t3" x="616" y="410" {FONT} font-size="22">You accept every step · signed packages only · undo</text>'
        f'<text class="t4" x="616" y="520" {FONT} font-size="20">Installs BepInEx and the EPIC3D mods for LethalFantasy</text>', '<defs><clipPath id="mm-s"><rect width="576" height="640"/></clipPath><linearGradient id="mm-f"><stop offset="0" stop-color="#191528" stop-opacity="0"/><stop offset="1" stop-color="#191528"/></linearGradient></defs>\n'),
}


def render(source: Path, target: Path, w: int, h: int, tmp: str):
    page = Path(tmp) / (target.stem + ".html")
    page.write_text(f'<body style="margin:0;background:transparent"><img style="display:block" width="{w}" height="{h}" src="{source.as_uri()}">', encoding="utf-8")
    subprocess.run([EDGE, "--headless", "--disable-gpu", "--hide-scrollbars", "--allow-file-access-from-files", "--default-background-color=00000000",
                    f"--user-data-dir={tmp}/edge", f"--window-size={max(w, 600)},{max(h, 400)}", f"--screenshot={target}", page.as_uri()], check=True, capture_output=True, timeout=40)
    Image.open(target).convert("RGBA").crop((0, 0, w, h)).save(target, optimize=True)


for name, text in files.items():
    (OUT / name).write_text(text, encoding="utf-8")
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
    render(OUT / "modmanager_social.svg", OUT / "modmanager_social.png", 1280, 640, tmp)
    render(OUT / "modmanager_icon_160.svg", ROOT / "src/LFModManager/UI/logo.png", 112, 112, tmp)
    sizes = {16: "16", 24: "32", 32: "32", 48: "32", 64: "160", 256: "160"}
    images = []
    for size, source in sizes.items():
        png = Path(tmp) / f"{size}.png"
        render(OUT / f"modmanager_icon_{source}.svg", png, size, size, tmp)
        images.append(Image.open(png).copy())
    images[-1].save(ROOT / "src/LFModManager/app.ico", sizes=[(s, s) for s in sizes], append_images=images[:-1])
print("ok")
