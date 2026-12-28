"""Creates tests/LFModManager.Tests/data: Ed25519 vectors made with the `cryptography` package, small fake mods, and
packages signed with a throw-away test key (kept nowhere). Needs `dotnet` for the fake mods."""
import base64, io, json, os, subprocess, sys, tempfile, zipfile
from pathlib import Path
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sign_releases import file_list, main_dll

OUT = Path(__file__).resolve().parent.parent / "tests/LFModManager.Tests/data"
raw = lambda k: k.public_key().public_bytes(Encoding.Raw, PublicFormat.Raw)
b64 = lambda b: base64.b64encode(b).decode()
vectors = []
for i in range(40):
    k, m = Ed25519PrivateKey.generate(), os.urandom(i * 7)
    vectors.append({"Key": b64(raw(k)), "Message": b64(m), "Signature": b64(k.sign(m))})
(OUT / "vectors.json").write_text(json.dumps(vectors))

key = Ed25519PrivateKey.generate()
(OUT / "test-key.txt").write_text(b64(raw(key)))
CS = '''[assembly: System.Reflection.AssemblyVersion("{v}.0")]
namespace BepInEx {{ }}
[BepInEx.BepInPlugin("{g}", "{n}", "{v}")] public class Plugin {{ }}'''


def dll(tmp, name, guid, version):
    d = Path(tmp) / f"{name}{version}"
    d.mkdir()
    (d / "a.cs").write_text(CS.format(v=version, g=guid, n=name))
    (d / f"{name}.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework>'
        '<GenerateAssemblyInfo>false</GenerateAssemblyInfo><DebugType>none</DebugType></PropertyGroup><ItemGroup><ProjectReference Include="../api/BepInEx.csproj"/></ItemGroup></Project>')
    subprocess.run(["dotnet", "build", "-c", "Release", "-v", "q", "-nologo", str(d), "-o", str(d / "out")], check=True)
    return (d / "out" / f"{name}.dll").read_bytes()


def pack(name, files, sign=True):
    b = io.BytesIO()
    with zipfile.ZipFile(b, "w", zipfile.ZIP_DEFLATED) as z:
        for n, d in files.items():
            z.writestr(n, d)
    (OUT / name).write_bytes(b.getvalue())
    if sign:
        (OUT / (name + ".sig")).write_text(b64(key.sign(b.getvalue())) + "\n")


with tempfile.TemporaryDirectory() as tmp:
    api = Path(tmp) / "api"
    api.mkdir()
    (api / "a.cs").write_text("namespace BepInEx { public class BepInPlugin : System.Attribute { public BepInPlugin(string a, string b, string c) { } } }")
    (api / "BepInEx.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup></Project>')
    pad = "com.epicopy.lethalfantasygamepad"
    p1, p2, p3 = (dll(tmp, "LFGamepad", pad, v) for v in ("0.1.0", "0.2.0", "0.3.0"))
    other = dll(tmp, "Stranger", "some.other.mod", "1.0.0")
    haptics = dll(tmp, "SimHubTelemetry", "com.epicopy.copilot.simhubtelemetry", "1.4.0")
home = "BepInEx/plugins/LethalFantasyGamepad/"
pack("pad-0.1.0.zip", {home + "LFGamepad.dll": p1, home + "old.txt": "old"})
pack("pad-0.2.0.zip", {home + "LFGamepad.dll": p2, home + "new.txt": "new", home + "game-versions.txt": "1.0.2, 1.0.3\n"})
listed = {home + "LFGamepad.dll": p3, home + "a.bundle": b"bundle", home + "game-versions.txt": b"1.0.3\n"}
assert main_dll(listed, [pad]) == (home + "LFGamepad.dll", pad, "0.3.0")
pack("pad-0.3.0.zip", {**listed, home + "LFGamepad.dll.signed": file_list(listed, pad, key)})
pack("unsigned.zip", {home + "LFGamepad.dll": p2}, sign=False)
pack("escape.zip", {home + "LFGamepad.dll": p2, "BepInEx/plugins/../../../evil.dll": "x"})
pack("gamefile.zip", {home + "LFGamepad.dll": p2, "LethalFantasy_Data/Managed/Assembly-CSharp.dll": "x"})
pack("script.zip", {home + "LFGamepad.dll": p2, home + "run.bat": "x"})
pack("stranger.zip", {"BepInEx/plugins/Stranger.dll": other})
pack("mixed.zip", {home + "LFGamepad.dll": p2, home + "Stranger.dll": other})
pack("haptics.zip", {"SimHubTelemetry.dll": haptics, "LethalFantasy.simdef": '{"UniqueId": "530205f6-c531-4c7a-b079-4e73679e2910"}'})
print("written to", OUT)
