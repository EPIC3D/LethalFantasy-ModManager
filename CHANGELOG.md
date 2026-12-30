# Changelog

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
