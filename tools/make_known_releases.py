"""Creates src/LFModManager/known_releases.json: checksums of the dll and bundle files in every mod release on GitHub.
With it the manager can tell an official release from a changed one, however it was installed.
Look at the printed list before you release: only what is really yours may be in it."""
import hashlib, io, json, re, sys, urllib.request, zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
catalog = (ROOT / "src/LFModManager/Core/Catalog.cs").read_text(encoding="utf-8")
MODS = re.findall(r'Id = "(\w+)", Name = "[^"]+", Repo = "([^"]+)"', catalog)

# Game versions the old releases were tested with, from their changelogs and READMEs. Default: 1.0.3.
GAME = {("SimHubHaptics", "1.1.0"): "1.0.2", ("SimHubHaptics", "1.2.0"): "1.0.2", ("SimHubHaptics", "1.3.0"): "1.0.2, 1.0.3", ("SimHubHaptics", "1.3.1"): "1.0.2, 1.0.3"}


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "LFModManager-tools"}), timeout=60) as r:
        return r.read()


def game(data):
    """The versions in game-versions.txt of the package, if it has one."""
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        texts = [z.read(n).decode("utf-8-sig") for n in z.namelist() if n.lower().endswith("game-versions.txt")]
    return ", ".join(w for l in texts[0].splitlines() if not l.lstrip().startswith("#") for w in re.split(r"[,\s]+", l) if w) if len(texts) == 1 else None


def releases(mod):
    name, listing = mod
    out = []
    for r in listing:
        assets = {a["name"]: a for a in r["assets"]}
        for a in assets.values():
            if r["draft"] or not a["name"].endswith(".zip") or "-Voices-" in a["name"]: # voice packs have no dll and are large
                continue
            data = get(a["browser_download_url"])
            sha = hashlib.sha256(data).hexdigest()
            digest = a.get("digest")
            if digest and digest != "sha256:" + sha:
                sys.exit(f"{a['name']}: GitHub names another checksum")
            with zipfile.ZipFile(io.BytesIO(data)) as z:
                files = {n.replace("\\", "/").split("/")[-1]: hashlib.sha256(z.read(n)).hexdigest() for n in z.namelist() if n.lower().endswith((".dll", ".bundle"))}
            if files:
                out.append({"Mod": name, "Release": r["tag_name"], "Zip": a["name"], "ZipSha256": sha, "Signed": a["name"] + ".sig" in assets, "Game": game(data) or GAME.get((name, r["tag_name"].lstrip("v")), "1.0.3"), "Files": files})
            print(f"{name:16} {r['tag_name']:9} {a['name']:46} {len(files)} files  {'digest ok' if digest else 'no digest on GitHub'}")
    return out


# GitHub allows 60 such questions an hour; ask them all before the downloads
LISTS = [(name, json.loads(get(f"https://api.github.com/repos/{repo}/releases?per_page=100"))) for name, repo in MODS]
with ThreadPoolExecutor(4) as pool:
    found = [x for part in pool.map(releases, LISTS) for x in part]
(ROOT / "src/LFModManager/known_releases.json").write_text(json.dumps(found, indent=1) + "\n", encoding="utf-8")
print(len(found), "releases")
