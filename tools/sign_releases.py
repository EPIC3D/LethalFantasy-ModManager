"""Maintainer tool: check and sign release zips. The .sig format is the one of Voice Crucible; the key is its own.

  python tools/sign_releases.py <private-key-file> <release.zip> [more.zip ...]

For each zip: virus scan with Windows Defender, look for unexpected files, add a signed list of the files ("<mod>.dll.signed",
so the manager also recognises a mod that was copied in by hand), sign the zip, write <release.zip>.sig. The key must belong
to the public key that is built into the Mod Manager. The zip changes: upload THIS zip, not an earlier copy. Upload BOTH files to the GitHub release.
Keep the private key OUTSIDE every repository. The passphrase is typed each time and never stored.
"""
import base64
import getpass
import hashlib
import os
import re
import subprocess
import sys
import zipfile
from pathlib import Path

from cryptography.hazmat.primitives import serialization

ROOT = Path(__file__).resolve().parent.parent
FORBIDDEN = (".bat", ".cmd", ".ps1", ".vbs", ".js", ".lnk", ".url", ".msi", ".scr", ".com", ".reg", ".hta", ".pdb", ".pem", ".key")


def defender() -> Path:
    path = Path(os.environ["ProgramFiles"]) / "Windows Defender" / "MpCmdRun.exe"
    if not path.exists():
        sys.exit("NOT signed: Windows Defender was not found, so the packages cannot be scanned")
    return path


def check(path: Path) -> None:
    """Exit unless the zip looks right and Defender reports nothing."""
    with zipfile.ZipFile(path) as z:
        names = z.namelist()
    bad = [n for n in names if n.lower().endswith(FORBIDDEN)
           or n.lower().endswith(".exe") and n != "ModManager/LFModManager.exe"]
    if bad:
        sys.exit(f"NOT signed: {path.name} contains files that do not belong in a release: {bad}")
    print(f"\n{path.name}\n  SHA-256 {hashlib.sha256(path.read_bytes()).hexdigest()}")
    for n in names:
        print("  ", n)
    # voice packs have no dll; the manager is not a mod
    if any(n.lower().endswith(".dll") for n in names):
        lists = [n for n in names if n.replace("\\", "/").split("/")[-1].lower() == "game-versions.txt"]
        with zipfile.ZipFile(path) as z:
            text = z.read(lists[0]).decode("utf-8-sig") if len(lists) == 1 else ""
        words = [w for line in text.splitlines() if not line.lstrip().startswith("#") for w in re.split(r"[,\s]+", line) if w]
        if len(lists) > 1 or lists and not (words and all(re.fullmatch(r"\d{1,4}\.\d{1,4}(\.\d{1,4})?", w) for w in words)):
            sys.exit(f"NOT signed: {path.name} needs one game-versions.txt with versions only, for example: 1.0.2, 1.0.3")
        print("   Tested with game version: " + ", ".join(words) if lists else
              "   ATTENTION: no game-versions.txt. The manager will show 'Not known whether it was tested with your game version'.")
    scan = subprocess.run([str(defender()), "-Scan", "-ScanType", "3", "-File", str(path.resolve()), "-DisableRemediation"],
                          capture_output=True, text=True)
    if scan.returncode != 0:
        sys.exit(f"NOT signed: the virus scan of {path.name} failed or found something:\n{scan.stdout}{scan.stderr}")
    print("   Windows Defender: no threat found")


def catalog() -> dict:
    """ID -> name of the mods the manager installs."""
    source = (ROOT / "src/LFModManager/Core/Catalog.cs").read_text(encoding="utf-8")
    return {g: i for i, g in re.findall(r'Id = "(\w+)", Name = "[^"]+", Repo = "[^"]+".*?Guids = new\[\] \{ "([^"]+)"', source, re.S)}


def main_dll(files: dict, guids) -> tuple:
    """The dll that declares one of these IDs in [BepInPlugin(ID, name, version)]: (path, ID, version)."""
    found = []
    for name, data in files.items():
        for guid in guids if name.lower().endswith(".dll") else ():
            g = guid.encode()
            for m in re.finditer(re.escape(b"\x01\x00" + bytes([len(g)]) + g), data):
                rest = data[m.end():m.end() + 400]
                title = rest[0] if rest else 255
                size = rest[title + 1] if title < 128 and len(rest) > title + 1 else 0
                version = rest[title + 2:title + 2 + size]
                if re.fullmatch(rb"\d+(\.\d+){1,3}", version):
                    found.append((name, guid, version.decode()))
    if len(found) != 1:
        raise ValueError(f"exactly one mod of the manager's list was expected, found: {found}")
    return found[0]


def file_list(files: dict, guid: str, key) -> bytes:
    """See SignedList.cs."""
    lines = ["lethalfantasy-mod-files 1", guid] + [f"{hashlib.sha256(d).hexdigest()} {n}" for n, d in sorted(files.items())]
    body = ("\n".join(lines) + "\n").encode("utf-8")
    return body + b"signature " + base64.b64encode(key.sign(body)) + b"\n"


def add_list(path: Path, key) -> None:
    """Puts the signed list beside the dll of the mod. Packages without a dll (voices, the manager) stay as they are."""
    with zipfile.ZipFile(path) as z:
        entries = [(i, z.read(i)) for i in z.infolist() if not i.filename.endswith(".signed")]
    files = {i.filename: d for i, d in entries if not i.is_dir()}
    if not any(n.lower().endswith(".dll") for n in files):
        return
    dll, guid, version = main_dll(files, catalog())
    fresh = path.with_name(path.name + ".new")
    with zipfile.ZipFile(fresh, "w", zipfile.ZIP_DEFLATED) as z:
        for i, d in entries:
            z.writestr(i, d)
        z.writestr(dll + ".signed", file_list(files, guid, key))
    os.replace(fresh, path)
    print(f"added {dll}.signed ({guid} {version}, {len(files)} files)")


def main() -> None:
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    zips = [Path(a) for a in sys.argv[2:]]
    for z in zips:
        check(z)
        with zipfile.ZipFile(z) as f:
            files = {n: f.read(n) for n in f.namelist()}
        if any(n.lower().endswith(".dll") for n in files):
            try:
                print("   Mod: %s, %s, version %s" % main_dll(files, catalog()))
            except ValueError as e:
                sys.exit(f"NOT signed: {z.name}: {e}")
    if input("\nIs this exactly what you want to publish? [y/N] ").strip().lower() != "y":
        sys.exit("nothing signed")
    key = serialization.load_pem_private_key(Path(sys.argv[1]).read_bytes(), getpass.getpass("Passphrase of the signing key: ").encode())
    source = (ROOT / "src/LFModManager/Core/Signature.cs").read_text(encoding="utf-8")
    built_in = re.search(r'MaintainerKey = "([^"]+)"', source).group(1)
    public = key.public_key().public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
    if base64.b64encode(public).decode() != built_in:
        sys.exit("NOT signed: this key does not belong to the public key in the Mod Manager")
    for z in zips:
        add_list(z, key)
        z.with_name(z.name + ".sig").write_text(base64.b64encode(key.sign(z.read_bytes())).decode() + "\n")
        print("signed", z, "\n  SHA-256", hashlib.sha256(z.read_bytes()).hexdigest())


if __name__ == "__main__":
    main()
