# How it works

## 1. Install or update a mod

Every violet box is a step that you see first and accept or decline. Declining changes nothing further.

```mermaid
flowchart TD
    check["Check for updates"] --> signed{"Does the release have a signature?"}
    signed -- "no" --> refused["Cannot be installed"]
    signed -- "yes" --> s1["Step 1: download and check"]
    s1 --> valid{"Signature valid?"}
    valid -- "no" --> stop["Stopped, nothing written to the game"]
    valid -- "yes" --> virus{"Threat reported by your antivirus?"}
    virus -- "yes" --> stop
    virus -- "no" --> older{"Older than the installed version?"}
    older -- "yes" --> stop
    older -- "no" --> s2["Step 2: save a restore point"]
    s2 --> s3["Step 3: write the files"]
    s3 --> ok{"All files written?"}
    ok -- "no" --> back["All changes are undone"]
    ok -- "yes" --> done["Done, listed in the installation report"]
    classDef step fill:#4c3a8f,stroke:#a78bfa,color:#ffffff
    classDef bad fill:#7f1d2d,stroke:#fb7185,color:#ffffff
    classDef good fill:#0b5f52,stroke:#2ee0c4,color:#ffffff
    class s1,s2,s3 step
    class refused,stop,back bad
    class done good
```

BepInEx goes the same way. It is not signed by us, so its checksum is compared with the one built into the manager.

## 2. Start the game

The files are checked again each time you press *Start game*.

```mermaid
flowchart TD
    start["Start game"] --> bep{"Is BepInEx changed?"}
    bep -- "yes" --> restore["Blocked: restore the original first"]
    bep -- "no" --> mods["Look at each mod that is turned on"]
    mods --> ours{"Does it use the ID of one of our mods?"}
    ours -- "no" --> unknown["Allowed, marked as unknown origin"]
    ours -- "yes" --> match{"Signed, or identical to an official release?"}
    match -- "yes" --> run["Allowed"]
    match -- "no" --> blocked["Blocked: the reason is shown, turn it off or replace it"]
    classDef bad fill:#7f1d2d,stroke:#fb7185,color:#ffffff
    classDef good fill:#0b5f52,stroke:#2ee0c4,color:#ffffff
    class restore,blocked bad
    class run,unknown good
```

The game starts when nothing is blocked. If there are warnings, they are listed first and you have to accept them each time,
even if you hid them in the window. This applies to the button only: the manager cannot stop a game that is started directly.
*Clean run* starts the game once with `--doorstop-enabled false`, an option of the loader of BepInEx. No mod is loaded and no mod file
is changed. Only a changed BepInEx or a folder that cannot be checked blocks it.

A mod that was not tested with your game version is only marked, never blocked. The version is the number in the game's own settings; for
releases the manager knows, the build id in `LethalFantasy_Data/boot.config` must fit too, otherwise the build is shown as unknown.

The tested versions come from the signed `game-versions.txt` in the package and from `COMPATIBILITY.md` in the repository of the mod, read by *Check for
updates* and kept in `ModManager/compatibility.json`. That table is not signed: it is only shown, and nothing is allowed or blocked because of it.

For each mod the manager also looks into `BepInEx/LogOutput.log`: parts of the game that the mod did not find, and its errors. It counts only if
that run is newer than the mod and the game. A log without problems does not prove that everything works.

## 3. What it reads and writes

```mermaid
flowchart LR
    github["GitHub: releases, signatures, newest game version, list of new mods, tested versions, read me, changelog and license texts"] -- "read" --> manager["Mod Manager"]
    manager -- "each file checked" --> antivirus["Your antivirus"]
    manager -- "writes, after you accept" --> folder
    subgraph folder["LethalFantasy folder"]
        bepinex["BepInEx: loader and mods"]
        data["ModManager: settings, backups, signed packages, copies of the save, report"]
    end
    save["Saved game"] -. "optional: read and copied before each start" .-> manager
    manager -. "optional, asked separately: one line of text" .-> simhub["SimHub registration"]
```

Nothing else outside the game folder is written. More: [Security](SECURITY.md).
