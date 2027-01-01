# Developing and releasing

.NET SDK to build, .NET Framework 4.8 (part of Windows) to run. The program has **no packages**: Ed25519 verification
(`Ed25519.cs`) and the dll reader (`DllReader.cs`) are our own small files, covered by the tests.

    dotnet build tests/LFModManager.Tests -c Release
    tests\LFModManager.Tests\bin\Release\net48\LFModManager.Tests.exe

With `LFMM_PART=2/4` in the environment it runs every fourth test; four at once are faster.

`python tools/make_test_data.py` makes new test packages with a throw-away key (only when they must change).

## Release a mod so the manager can install it

1. Build the zip as before: files under `BepInEx/plugins/...`, higher version in `[BepInPlugin]`.
   Put `game-versions.txt` beside the dll: the game versions you tested, for example `1.0.2, 1.0.3`. The manager compares it with
   the installed game and warns; it never blocks because of it.
   Add a row to `COMPATIBILITY.md` in the repository of the mod too: `| mod version | game versions | notes |`, plain numbers with commas. When an
   older release proves to work with a newer game, add that version to its row; no new release is needed.
   When a new game version is released, add its `build-guid` (from `LethalFantasy_Data/boot.config`) to `Builds` in `GameSupport.cs`.
2. Sign the exact file you upload (needs Python with `cryptography`):
   `python tools/sign_releases.py <private-key-file> <mod.zip> [more.zip ...]`
   It scans the zip with Windows Defender, lists its files, refuses a key that does not match the manager, and adds
   `<mod>.dll.signed`, the signed list that lets the manager recognise a mod copied in by hand. The zip changes by this: upload
   the one that lies beside the `.sig`.
3. Optional: `python tools/virustotal.py <mod.zip>` (needs your own free API key; asks before it uploads).
4. Upload **both** `<mod>.zip` and `<mod>.zip.sig`. The tag must be the version in the dll (`0.8.0` or `v0.8.0`):
   the manager refuses a package whose version differs from its tag.

Releases already online can be made installable the same way: download the zip, sign it, add the `.sig`.

## Settings file of a mod

If a mod opens a settings file with a name of its own, add it to `Catalog.cs`: `ConfigNames`, and `ConfigSince` = the first version that uses
it. With older versions, *Settings* then still opens `<ID>.cfg`, the file they read.

## Mod icons

`python tools/make_mod_icons.py` makes the pictures in `UI/mods` from the 32 px drawings in the mod repositories beside this one.

## Checksums of the releases already out

`python tools/make_known_releases.py` collects the checksums of all mod releases on GitHub, signed or not. Run it before every release of the manager. Check the printed list, then
build.

## Mod Menu, a plugin inside the manager

Source: `src/ModMenu`, taken over from the RealityCheck repository; this is the main copy. For the next version raise `Version`
in `Plugin.cs` and the project, then run `tools\build_modmenu.ps1`: it puts the dll into `src/LFModManager/LFModMenu.dll`. Since 0.3.1
the settings are in `BepInEx/config/modmenu.cfg`; the menu renames the old `com.epicopy.lfmodmenu.cfg` itself. Folder, file name and
GUID stay as they are. The game versions the plugins inside the manager were tested with are `BuiltInGame` in `Catalog.cs`: change them only
after a try in the game. Nothing else about the menu's place may change, so that there is never a second menu beside an old one. Described in [MOD_MENU.md](MOD_MENU.md); add new versions there.

RealityCheck brought the menu in its zip up to 0.7.0; since 0.7.1 only the manager does. Copies from those zips count as original
(`AlsoIn` in `Catalog.cs`), and the menu is a mod of its own: RealityCheck can be updated, turned off or removed without it.
Do not put the menu into a mod's zip again: an older manager would call a newer copy unknown.

## Save Guard, the plugin inside the manager

Source: `src/SaveGuard`. `tools\build_saveguard.ps1` builds it against a game folder with BepInEx and copies the dll to
`src/LFModManager/LFSaveGuard.dll`, which is embedded in the manager and covered by its signature. An installed copy counts as original
only if it is identical to that file, so build it only when its code changed: users of the older one must then press *Replace*,
and *Start game* is blocked until they do.

## Release the manager

Raise both versions in `LFModManager.csproj`, run `tools\pack.ps1`, sign the zip, upload zip and `.sig` to a release of
`EPIC3D/LethalFantasy-ModManager` with the tag `v<version>`, and put the SHA-256 in the release text.

A new mod: add it to `Catalog.cs` and release the manager. To announce it earlier, add it to `mods.json` in
`EPIC3D/Lethal-Fantasy-Projects` (branch `main`): `name` (up to 40 characters), `description` (up to 200) and `repo`
(`EPIC3D/...` only). That list is not signed, so the manager only shows it and never installs from it. Mods it already knows are
left out, so they can stay in the list.

Changed terms: raise `Terms.Version`, and users are asked again.

## Signing key

The manager and all mods share one key; Voice Crucible has another one. `python tools/make_key.py <new-private-key-file>` makes it
(once): it writes the encrypted private key and prints the public one, which belongs into `MaintainerKey` in `Core/Signature.cs`.
Changing the key after the first release locks out everyone who has the manager: they would have to download a new one by hand.

## Protect the releases

- Two-factor login on GitHub; the signing key outside every repository, with a backup.
- Turn on **immutable releases** in the repository settings: published files and tags can then not be swapped. Create the
  release as a draft, add zip and `.sig`, then publish.
