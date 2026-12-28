# Your mod in the MODS tab

For makers of LethalFantasy BepInEx mods. See [Mod Menu](MOD_MENU.md) for what the tab is. Tested with game beta 1.0.3.

## In short

- **No dependency and no API.** Do not reference `LFModMenu.dll`. The tab reads the BepInEx `ConfigFile` of every loaded plugin.
- A setting appears if it is a `bool`, an `enum`, or an `int` / `float` / `double` **with an `AcceptableValueRange`**.
- A change in the tab sets `ConfigEntry.Value` at once: read `.Value` when you need it, or listen to `SettingChanged`. Do not copy
  values in `Awake`.

## What becomes what

| Setting | Control | Notes |
|---|---|---|
| `bool` | toggle | |
| any `enum` | dropdown | names are made readable: `BottomLeft` → `BOTTOM LEFT` |
| `int` with `AcceptableValueRange<int>` | slider | whole numbers |
| `float` / `double` with `AcceptableValueRange<…>` | slider | range below 10: two decimals; below 100: one; else none |
| `string`, `KeyboardShortcut`, `Color`, numbers without a range, `AcceptableValueList` | not shown | only in the `.cfg` file |

- **Mod name** = the *name* in `[BepInPlugin(GUID, Name, Version)]`; mods are sorted by it.
- **Sections** are small headings, only if the mod has more than one.
- **Labels** come from the key: `TipInterval` → `TIP INTERVAL`, `HUDScale` → `HUD SCALE`.
- The **description** is not shown, but the search finds it. Do not rely on an exact order of the rows.

## Checklist

1. Give the plugin a readable name.
2. Use short keys that read well as labels (`ShowWeight`, `Volume`) and do not repeat the section in them.
3. Use sections a player understands: `General`, `Audio`, `Debug`.
4. Give every number a player may change a range; its limits are the ends of the slider:

   ```csharp
   Volume = Config.Bind("Audio", "Volume", 0.8f,
       new ConfigDescription("Master volume of the voices.", new AcceptableValueRange<float>(0f, 1f)));
   ```

5. Use an enum instead of special texts or numbers for a choice.
6. Apply changes at once. A slider sends many of them while it is dragged, so keep the handler light:

   ```csharp
   Volume.SettingChanged += (_, __) => ApplyVolume();
   ```

7. Keep settings for developers out of the tab by giving them a type it does not show, for example `string`.

## A settings file of your own

BepInEx names the file after the GUID. If your plugin opens a `ConfigFile` with a nicer name, the tab cannot see it by itself. Put a
static property or field named `ModMenuEntries` on the plugin class:

```csharp
public static IEnumerable<ConfigEntryBase> ModMenuEntries =>
    Cfg == null ? new ConfigEntryBase[0] : new ConfigEntryBase[] { Cfg.Enabled, Cfg.Volume };
```

The same rules for types apply. A missing or failing list is ignored.

## Good to know about this game

- **The game destroys the GameObjects of plugins when a scene loads.** `Plugin.Update()` stops then, and Unity's `== null` says that the
  plugin is gone, although the object and its `Config` still live. For work in every frame, patch a method of the game with Harmony
  (`GameUI.Update`, `PauseMenu.Update`).
- The tab is built when the settings window starts. Values changed in the `.cfg` file while the game runs are not picked up by it.
