# Security

**Mods are programs.** They run with your rights, and BepInEx does not isolate them. Install only what you trust.

## What is checked before anything is written

1. **Origin:** downloads come over HTTPS from GitHub only; redirects to other sites are refused.
2. **Signature:** Ed25519 over the whole zip, with the public key built into the program. Someone who takes over the
   GitHub account still cannot make a valid package. BepInEx is not ours to sign: one version is pinned by its SHA-256.
3. **Identity and version:** read from the dll inside the signed zip, never from the release name. An older version,
   another signed package offered in place of the right one, or an old package under a newer release name is refused.
4. **Contents:** only `BepInEx\plugins` and `BepInEx\patchers` (documents go to `ModManager\extras`). Programs, scripts,
   game files, paths out of the game folder and links to other places are refused.
5. **Antivirus:** the files are handed to the antivirus of the computer through Windows' AMSI interface. If no antivirus
   answers, the step says so. "No threat reported" is not a guarantee.

An installed BepInEx is compared with the original files of the pinned version at every start, including which dll
`doorstop_config.ini` starts and that it adds no other folder for system libraries. BepInEx has no signature of its own, and it does not check the mods it loads.

Every new package holds a signed list of its files (`<mod>.dll.signed`, beside the dll). With it a mod that was extracted by hand is
recognised without the package: every dll and bundle of the mod must be in the list, and the list must carry the maintainer's
signature for exactly this mod. Our releases that were out before this version of the manager are recognised by the SHA-256 of their dll
and bundle files (`known_releases.json`, built into the program). This tells what is installed; unsigned packages still cannot be installed or updated.

The mod list is part of the program; nothing on the internet can add a mod to it.

A dll that is damaged so that its ID cannot be read, but that contains the ID of one of our mods, counts as a changed copy of
that mod. A plugin folder that is a link to another place is listed as not checked.

There is no "install anyway". Whatever fails a check is not installed, not turned on, and not brought back by Undo. (If a
change fails half-way, the files that were there before are put back.) Someone who still wants such a file has to copy it by hand.

## What it cannot protect against

- A stolen **signing key**, or a harmful package signed by mistake. If that happens, a notice goes on GitHub: do not
  update then, download the new manager by hand.
- A computer that is already infected, or someone who can change files in the game folder, including the manager.
- What a mod does while the game runs, bugs, and lost saved games.
- Files that already lie in the folder where you unzip the manager: Windows also looks there for parts of a program. Unzip it into
  a new, empty folder or into the game folder, not into *Downloads*.
- Someone who blocks GitHub, or shows an old release as the latest: you would not hear of a new version.

## SimHub setup help

It reads where SimHub is installed, the Windows signature of `SimHubWPF.exe` and its publisher, SimHub's registration of
LethalFantasy and its log. It does not download or install SimHub.

The saved game (`%USERPROFILE%\AppData\LocalLow\LadyAlice\LethalFantasy\kiri_save.json`) is read only if you allow its backup, and never changed.

**The only write outside the game folder**, optional and accepted separately: one line of text (the path of
`LethalFantasy.simdef`) in `%localappdata%\SimHub\ExternalSims\Registrations\<id>.simlink`. The earlier content is saved and
can be put back. Because a `.simdef` can name a program that SimHub starts, only the file from a signed, unchanged package
is registered.

## Live voice (Kokoro)

Python and Kokoro are separate programs by other makers. The signature of the manager does not cover them, and the manager neither
installs nor starts them: it shows the commands, and you run them. The commands name exact versions of Kokoro and soundfile; what these
two need in turn is chosen by pip. The small server script comes from one fixed version and is compared with its checksum before the
command that starts it is shown.

## Privacy

Only GitHub is contacted, only to look for and download releases, to read a short list of new mods by EPIC3D (only shown, never installed from) and the tables of tested game versions of the mods (only information), to show the read me, changelog or license of a mod when you ask for it, and to read the newest game version
from the file that the game itself uses. No telemetry, no account. The setup help for the live voice
also asks the Kokoro server on your own computer whether it runs. Your antivirus may send
files to its maker, depending on its settings.

## Report a problem

Open a GitHub issue without details of the weakness and ask for a private contact, or use private vulnerability
reporting if it is enabled.
