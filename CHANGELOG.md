# Changelog

## 0.2.0

- A build of the game that still carries the number of an older release is recognised. Mods are no longer shown as tested with it.
- When the download was unzipped into a folder of its own inside the game folder, the manager now offers to copy itself to its place, as it does from anywhere else.
- A mod that is not installed has a **Check for updates** button of its own; it becomes **Install** when there is a signed release. The hint beside it stands out.
- A mod that was not tested with your game shows **⚠ Untested** on its tile, and its page says why in yellow.
- Every mod shows whether the log of the last run has problems with it, also when a mod reports a missing part of the game only as a warning.
- *Check for updates* reads `COMPATIBILITY.md` of every mod: you see before the download which game versions a release was tested with, and a mod that proves to work with a newer game no longer needs a new release to say so.
- A newer release for another game version is not offered as an update while the one you have fits your game. *Update anyway* still installs it.
- What a mod's table says about a version, such as a part that does not work, is shown on its page.
- **Report problems** shows the versions and the problems of the last run as a text to copy into a bug report. Of paths outside the game folder only the file name stays, and nothing is sent.
- **What's new** at the bottom shows the changelog of the Mod Manager at any time.
- All buttons at the bottom fit at every window size, and the state on a small tile is no longer cut off.
- BepInEx has its own logo, and the tile of a Mod Manager update shows the manager's own.

[VirusTotal](https://www.virustotal.com/gui/file/bc827adda0e803b2a697499e3efe14f93e306353dc807046b35d4238140d46b5) of `LFModManager-0.2.0.zip`: no security vendor flagged it (2027-01-01).

## 0.1.1

- **Settings** finds the new names of the settings files: `HandleWithCare.cfg`, `manabound.cfg`, `letitsnow.cfg`, `gamepad.cfg`, `virtualreality.cfg` and
  `simhubhaptics.cfg`. With an older version of a mod it still opens the file that this version reads. The setup help for Gamepad and Virtual Reality uses them too.
- **Changelog** button for every mod, also when its package does not contain the text; it is then read from GitHub.
- **GitHub page** button for BepInEx.
- A new Handle With Care copied by hand over 0.10.0 or older is no longer blocked: the old `LFPoke.dll` that stays beside it is recognised as an original.
- Knows the checksums of the newest releases of all mods.

## 0.1.0

First version: finds the game, installs BepInEx 5.4.23.5, installs / updates / turns off / removes signed mods, updates
itself, restore points with undo, installation report, settings editor for the mods, read me and license viewer, setup help for SimHub, VR, gamepad, voices and the live voice, terms and security information at the first start.

Mods that were copied in by hand are recognised as originals: by the signed list in every new package, or by the checksums of the earlier releases.

Comes with two optional plugins: [Mod Menu](docs/MOD_MENU.md) 0.3.1 (the MODS tab in the game's settings, until now part of RealityCheck) and Save Guard 0.1.0 (copies of the saved game).
