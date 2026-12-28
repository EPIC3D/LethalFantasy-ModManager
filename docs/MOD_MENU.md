# Mod Menu

A small, optional BepInEx plugin that adds a **MODS** tab to the game's settings (*Settings → MODS*), for every installed mod.
It comes inside the Mod Manager: choose **Mod Menu** in the list and press **Install**. No mod needs it; without it, change the
settings in the Mod Manager or in the files in `BepInEx\config`.

## What it does

- Lists the settings of **every** installed BepInEx plugin by itself, built from the game's own controls: on/off is a toggle, a choice
  is a dropdown, a number with a range is a slider. Changes count at once and are saved.
- Each mod is one line; click its name to open or close its settings. The open ones are remembered.
- The search box at the top shows only the settings that match, in all mods.
- Adds a `Plugins:` line under Level/Seed/Mods/Env in the pause menu.

Texts, key bindings and numbers without a range are not shown; they stay in the settings file of the mod.

## Its own settings

`BepInEx\config\modmenu.cfg`, written at the first start of the game with the plugin:

| Setting | Default | Meaning |
|---|---|---|
| `TabTitle` | `MODS` | Text of the tab |
| `HiddenPlugins` | *(empty)* | IDs of plugins to leave out, separated by commas |
| `ShowOwnSettings` | `false` | Lists the settings of Mod Menu too |
| `PauseMenuPluginLine` | `Names` | `Off`, `Count` or `Names` |
| `OpenMods` | *(empty)* | The mods that are open in the tab; kept by the plugin itself |

## If you have it from RealityCheck

RealityCheck brought it up to 0.7.0, as *LF Mod Menu*. That copy keeps working, and RealityCheck can be updated or removed without it.
The Mod Manager recognises it and offers **Update**. Your settings are kept: at its first start the new version renames
`com.epicopy.lfmodmenu.cfg` to `modmenu.cfg`.

## For makers of mods

Usually there is nothing to do. [How to make your settings look good in the tab](MOD_MENU_FOR_MODS.md).

## Versions

- **0.3.1** – Comes with the Mod Manager. Named *Mod Menu*; the settings file is now `modmenu.cfg`.
- **0.3.0** (RealityCheck 0.6.0) – Mods open and close, and a search box filters the settings.
- **0.2.0** (RealityCheck 0.3.0) – Plugins with a settings file of their own can list settings with `ModMenuEntries`.
- **0.1.0** (RealityCheck 0.1.0) – MODS tab for every BepInEx plugin, `Plugins:` line in the pause menu.
