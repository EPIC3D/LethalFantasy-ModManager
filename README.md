<p align="center"><img src="docs/images/modmanager_banner.svg" alt="LethalFantasy – Mod Manager" width="600"></p>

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

## What the marks mean

| Mark | Meaning |
|---|---|
| ✔ Signed and unchanged | The package comes from the maintainer, and the files on disk are identical to it. Checked at every start. |
| ⚠ CHANGED after install | The package was signed, but a file is different, missing, or an extra dll is in its folder. |
| BepInEx: ✔ Original and unchanged | Its files are identical to the official version 5.4.23.5. Other versions "cannot be checked". |
| ⓘ Not signed, but identical to the official release | An older release from before signing. Its dll and bundle files match the checksums built into the manager. |
| ⚠ NOT signed, and DIFFERENT | It claims a version we released, but the files are not the same. Be careful: it was changed, or it is a test build. |
| ⚠ NOT signed | The origin cannot be proven. The manager never installs or updates such packages. |

**Blocked:** if a mod uses the ID of one of ours but does not match it, *Start game* is blocked. The manager says why and offers
to turn the mod off. Mods of others are only marked, not blocked;
they are listed under *Unknown mods and files*, where you can turn each one off and on, for example to find a faulty one.

**Before an update** the first step shows what is new, with buttons to all changes and the README on GitHub. Nothing is
downloaded until you accept it.

**Game version:** the manager reads the version of your game and shows whether each mod was tested with it. *Check for
updates* also says when a newer game is out, and which of your mods are not known to be tested with it yet. This is only a
warning, never a block: a mod may well work with a newer game.

## Your own modified version

**Of a mod:** its MIT license allows it, also to share it; keep the copyright and license text. Please give it **its own name and its own
BepInEx ID**, so nobody takes it for the original. With the same ID, BepInEx loads only one of the two, and this manager blocks it.
Game content inside a mod is not covered by the MIT license; see the license of each mod.

**Of this manager:** the zlib license allows it too. Mark it plainly as changed and do not present it as the original: give it
another name, and your own signing key and mod list.

## Optional

Check for updates at start · open signed updates automatically (each step still asks) · turn mods off without removing
them · SimHub setup help with live checks · install a signed zip from your computer (its `.sig` file next to it) · update the manager itself.

## Remove

Remove the mods in the manager, then delete the `ModManager` folder. Removing SimHub Haptics
in the manager also takes back its SimHub registration.

## Support

If you enjoy the game, please support its author, LadyAlice, first: <https://www.patreon.com/cw/LadyAliceR18>.
If you would also like to support the mods: <https://www.patreon.com/cw/Epycopy> or <https://ko-fi.com/E6Z42AUOBQ>. All of it is optional; nothing is locked.

This is an unofficial tool, not made or endorsed by the author of the game.

More: [Security](docs/SECURITY.md) · [Developing and releasing](docs/DEVELOPING.md) · License: [zlib](LICENSE)
