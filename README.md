<p align="center">
  <img src="docs/images/modmanager_banner.svg" alt="LethalFantasy – Mod Manager" width="600">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.repos.ModManager.total&color=green&label=Total%20Downloads" alt="Total Downloads">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.repos.ModManager.latest&color=blue&label=Latest%20Release" alt="Latest Release Downloads">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.via_manager&color=8b5cf6&label=Installs%20and%20updates%20with%20the%20manager" alt="Installs and updates with the manager">
</p>

<br>

# LethalFantasy Mod Manager

Installs BepInEx and the [EPIC3D mods](https://github.com/EPIC3D) for **LethalFantasy**, keeps them up to date, and
shows which installed mods are signed. Unofficial fan project, not affiliated with the game's creator.

- **Only the game folder.** No installer, no registry, no administrator rights. One optional exception, asked separately:
  a single line of text that registers the game in SimHub.
- **You accept every step.** Each step says what it does, why, and which files change. Cancel stops there.
- **Only signed packages.** The Ed25519 signature is checked before anything is written; your antivirus then checks the files.
- **Everything is documented.** `ModManager\Installation-report.html` lists what is installed and everything that was done.
- **No "install anyway".** If a check fails, the manager does not install it.
- **Undo.** Every change starts with a restore point. Undo only brings back files that are proven to be original. If a change fails, it is undone completely.

<p align="center"><img src="docs/images/manager_window.png" alt="The main window: the mods as icons, with the details of RealityCheck on the right" width="800"></p>

## Install

1. Download `LFModManager-<version>.zip` from this repository's Releases page and unzip it anywhere, for example in Downloads.
2. Start `LFModManager.exe`. It is the program itself, not an installer.
3. Read and accept the security information, terms and license.
4. Choose the game folder, or allow a search of the listed places. The manager then offers to copy itself into the folder
   `ModManager` of the game and starts again from there. The downloaded files are no longer needed.
5. Install BepInEx if it is missing, then choose your mods.

Next time start `ModManager\LFModManager.exe` in the game folder. You can also unzip the download straight into the game folder,
next to `LethalFantasy.exe`; step 4 is then skipped.

Needs 64-bit Windows 10 or 11. Windows may warn about an unknown publisher, because the program has no paid Windows
certificate. If you are unsure, compare the SHA-256 of the zip with the one on the release page.

**Which mods can it install?** All EPIC3D mods in its list; Mod Menu and Save Guard come with the manager. If you already have an older
official release of a mod, it keeps working, and *Update* replaces it with the signed one. Your settings are kept.

## How a mod gets into your game

```mermaid
flowchart LR
    github["Release on GitHub"] --> ask1{"You accept the download?"}
    ask1 -- "yes" --> check{"Signature valid, no virus reported?"}
    check -- "yes" --> ask2{"You accept each change?"}
    ask2 -- "yes" --> write["Restore point, then the files are written"]
    write --> play["Start game: the files are checked again"]
    ask1 -- "no" --> stop["Nothing is installed"]
    check -- "no" --> stop
    ask2 -- "no" --> stop
    classDef step fill:#4c3a8f,stroke:#a78bfa,color:#ffffff
    classDef bad fill:#7f1d2d,stroke:#fb7185,color:#ffffff
    classDef good fill:#0b5f52,stroke:#2ee0c4,color:#ffffff
    class ask1,ask2 step
    class stop bad
    class play good
```

Violet: your decision. The detailed diagrams, also of what the manager reads and writes, are in [How it works](docs/HOW_IT_WORKS.md).

## What the marks mean

| Mark | Meaning |
|---|---|
| ✔ Signed and unchanged | The package comes from the maintainer, and the files on disk are identical to it. Checked at every start. |
| ✔ Original and unchanged, copied in by hand | You extracted a signed release yourself. Its files match the signed list beside the dll (`.dll.signed`) or the checksums built into the manager. Keep that small file. |
| ⚠ CHANGED after install | The package was signed, but a file is different, missing, or an extra dll is in its folder. |
| BepInEx: ✔ Original and unchanged | Its files are identical to an official version: 5.4.23.5, or an older one from 5.4.11 on (x64). Any other version "cannot be checked". |
| ⓘ Not signed, but identical to the official release | An older release from before signing. Its dll and bundle files match the checksums built into the manager. |
| ⚠ NOT signed, and DIFFERENT | It claims a version we released, but the files are not the same. Be careful: it was changed, or it is a test build. |
| ⚠ NOT signed | The origin cannot be proven. The manager never installs or updates such packages. |

**The window** shows all mods as icons; the colour of the frame tells the state. Choose one to open its details and buttons on the right.
Esc, ✕ or the same icon closes them again.

**Blocked:** if a mod uses the ID of one of ours but does not match it, *Start game* is blocked. The manager says why and offers
to turn the mod off. It does not turn such a mod on again; only the signed version replaces it. (If you built it yourself, remove
`.disabled` from the file name by hand.) Mods of others are only marked, not blocked;
they stand after the other icons, behind a thin line, where you can choose each one and turn it off and on, for example to find a faulty one.

**Messages** at the top can be shrunk with *Hide* to one line that counts them. They come back when something new comes up and at
the next start of the manager. *Start game* still lists the warnings and starts only after you accept them.

**Before an update** the first step shows what is new, with buttons to all changes and the README on GitHub. Nothing is
downloaded until you accept it.

**Game version:** the manager reads the version of your game and shows whether each mod was tested with it. *Check for
updates* also says when a newer game is out, and which of your mods are not known to be tested with it yet. This is only a
warning, never a block: a mod may well work with a newer game.

**New mods:** *Check for updates* also reads a short list of new mods by EPIC3D from GitHub. A mod that this version of the
manager does not know is only shown, with a button to its page. It can be installed here after an update of the manager.

## Settings, read me, license

Choose a mod to see its buttons:

- **Settings** changes the settings file of the mod in `BepInEx\config`. Values are checked before saving, only the lines you
  changed are written, you accept the change first, and *Undo last change* brings the earlier file back. The game must be closed.
  The file appears after the first start of the game with the mod.
- **Read me**, **Changelog** and **License** show the texts installed with the mod, or else the ones on GitHub.
- **Setup help** (SimHub Haptics, Virtual Reality, Gamepad) shows what is ready and what is missing: for example the VR program
  that Windows uses, or whether the mod would find your controller.
- **Voices…** (Text to Speech): the voices are your own files. Make them with
  [Voice Crucible](https://github.com/EPIC3D/LethalFantasy-VoiceCrucible) or any other way, or take the English demo pack from
  release 0.5.0 of the mod. The window shows where to copy them, opens that folder, and checks whether every file of a voice
  pack arrived. The manager never copies, changes or removes voices.
- **Live voice…** (Text to Speech) helps to set up Kokoro, an optional voice engine on your own computer for lines without a voice
  file. It checks what is ready and gives the commands, which you run yourself.

## Do the mods load at all?

Choose the **BepInEx** icon. It shows whether BepInEx is turned on (`doorstop_config.ini`), when it last ran with the game, how
many mods it loaded, and which ones it could not load and why. *Open log* opens the full log, which is useful when you report a
problem. If the manager started the game and BepInEx did not start with it, it says so.

## Is it a mod? Clean run

*Clean run* starts the game once without BepInEx and without any mod, so you can see whether a problem comes from a mod. Nothing
is turned off, removed or changed: the next *Start game* uses your mods again. The saved game is the same one as always.

It also works while a mod blocks *Start game*, because no mod is loaded. It needs an unchanged BepInEx 5.4.23.2 or newer: older ones do not know the switch.

## Never in the background

The manager runs only while its window is open, and closes itself when it has started the game. It does not start with Windows or
with the game.

## Mod Menu

**Mod Menu** adds a MODS tab to the game's settings (*Settings → MODS*), where you change the settings of your mods while you play:
every installed mod is in it, with a search box. It comes inside the manager: install it from the list. No mod needs it.
RealityCheck up to 0.7.0 brought the same plugin; a copy from there keeps working, and the manager can update it.
[More about Mod Menu](docs/MOD_MENU.md) · [For makers of mods](docs/MOD_MENU_FOR_MODS.md)

## Saved games

The game has one save and overwrites it. If you allow it, *Start game* first copies it to `ModManager\saves` in the game folder,
when it changed since the last copy. The save itself is only read, and copies are never deleted.

**Save Guard (optional)** is a small plugin that comes inside the manager. Install it from the list to get copies from within the game
too: at each game start, also without the manager; before the cheat code unlocks everything; and before *reset save* in the
game's settings. Before the last two it lets the game save first, so the copy holds your latest progress.

**Before you update the game**, keep the `ModManager` folder: the first start of the new version copies the save as the old
version left it. If you put the new version into another folder, the earlier copies stay in the old one.

To bring one back: close the game, open `%USERPROFILE%\AppData\LocalLow\LadyAlice\LethalFantasy`, keep the present
`kiri_save.json` somewhere, then put the copy there under the name `kiri_save.json`. The manager does not do this for you, because
it does not write there. The save also holds the settings of the game (keys, volume, graphics). Progress that mods keep elsewhere is not in it.
**Deleting the `ModManager` folder deletes the copies too.**

## Your own modified version

**Of a mod:** its MIT license allows it, also to share it; keep the copyright and license text. Please give it **its own name and its own
BepInEx ID**, so nobody takes it for the original. With the same ID, BepInEx loads only one of the two, and this manager blocks it.
Game content inside a mod is not covered by the MIT license; see the license of each mod.

**Of this manager:** the zlib license allows it too. Mark it plainly as changed and do not present it as the original: give it
another name, and your own signing key and mod list.

## Optional

Check for updates when the manager opens · open signed updates automatically (each step still asks) · turn mods off without removing
them · SimHub setup help with live checks · install a signed zip from your computer (its `.sig` file next to it) · update the manager itself.

## Remove

Remove the mods in the manager, then delete the `ModManager` folder. Removing SimHub Haptics
in the manager also takes back its SimHub registration.

## More

[How it works](docs/HOW_IT_WORKS.md) · [Security](docs/SECURITY.md) · [Developing and releasing](docs/DEVELOPING.md)

This is an unofficial tool, not made or endorsed by the author of the game.

## License

[zlib](LICENSE)

The BepInEx logo in the program comes unchanged from the [BepInEx project](https://github.com/BepInEx/BepInEx/tree/master/assets/logos) and is under its license,
LGPL-2.1 (`BepInEx-LICENSE.txt` in the download, [`licenses`](licenses/BepInEx-LICENSE.txt) here). The Mod Manager is not made or endorsed by the BepInEx project.

## Support

If you enjoy the game, please support its author, LadyAlice, first:
<https://www.patreon.com/cw/LadyAliceR18>.

If you'd also like to support this tool and the mods (optional; nothing is locked):

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/E6Z42AUOBQ)
