# [Meitou Client] New Robotic Limbs Port

**Requires [New Robotic Limbs](https://steamcommunity.com/sharedfiles/filedetails/?id=3857104016) and MeitouClient 0.37.0–0.42.0.** This is an unofficial code mod, not a replacement for the archive. Original mod by Ganzorc, preservation upload by Strawander. No original game or Workshop assets are included.

This is not my mod. It is an unofficial port of New Robotic Limbs so it runs on Meitou, the open-source Kenshi engine. The idea, design and original mod belong to its author; all credit goes to them. I only rewrote it for Meitou's mod API. If the original author wants this port taken down or changed, tell me and I will do it.

## Enable in this order

1. Enable `ScarletDustArchive.mod` from the required item. A subscription alone is not enough.
2. Enable `ScarletDustAnimationLinks.mod` from this project after it and any supported animation mods. This internal name keeps the slot of the older link-only patch. Replace that patch; do not install a second copy.
3. Use the Meitou launcher and enable code mods only if you trust the code. This adapter does not run in the original Kenshi executable. It does not need a Steam login at runtime.

For a manual install use **only** the `ScarletDustAnimationLinks` folder from a verified release. Do not mix Workshop and manual copies. Do not enable `ScarletDust.mod` from a different edition. The adapter checks the module order and record origins, not the Steam identity of an arbitrary local folder. A refusal to apply code edits cannot unload other mods.

## What changes

- The archive supplies the map, people, limbs, items, research, art and animation files. The [FCS header](checks/Offline.cs) declares the archive as its sole data dependency and contains no records. The [code manifest](src/meitou.json) accepts 0.37.0 through 0.42.0 (inclusive). Use stable releases only: Meitou checks the base version, so it can also admit unsupported previews. The range is a loader check, not a claim that every intermediate build has been playtested.
- [Late data edits](src/Integration.cs) give an otherwise unchanged, unowned Scarlet Dust a local faction with default relation zero. This lets the engine consider the original resident squad when assigning a house. No forced spawn, extra guards, hostility, AI or dialogue edits. Neutral starting relations do not prevent combat.
- The adapter checks the eight original limb recipes and research links without changing them. It restores `generic use` on the robot limb smith only when the archive is the sole modifier, the list is empty and the stock animation is unchanged. Other assignments take priority.
- [Animation links](src/MotionLinks.cs) are conditional on known record sources, body mesh pairs and animation filenames. Optional packs are not required. Unknown bodies are skipped; a matching filename alone is not proof of visual compatibility.
- No save conversion or automatic import. Use a fresh game to evaluate the settlement. Existing worlds and graphical appearance are unverified. The adapter does not supply missing Rot assets or change the effects of removing a prosthetic leg.

## In-game checks for 2.0.0

In a fresh CPU-only game, Scarlet Dust housed Malenia with Ancient Blade and the Ancient Prosthesis blueprint. A separate test used a supplied blueprint to unlock, craft and collect one Ancient Arm (left) at a powered Skeleton Limb Bench. All eight recipe links were present; only that arm was crafted.

Four arm variants were fitted and returned. Removing Ancient Leg (left) was followed by loss of consciousness, so its return and the other three leg variants are unconfirmed. Combat checks were partial: 71 hits matched animations and damage, but one of four pairs did not attack. Graphics, existing saves and looting the blueprint were not tested.

## Build and check on Windows

Build against the oldest supported API to avoid requiring newer assemblies. Use a trusted complete [MeitouClient v0.37.0](https://github.com/VlcekM/MeitouClient/releases/tag/v0.37.0) win-x64 directory, Python 3.11+ and .NET SDK 11.0.100. In a source checkout outside the game, replace both example paths and choose an unused build number:

```powershell
python -I -B build.py 1 --sdk "C:\Program Files\dotnet" --client "D:\MeitouClient\versions\0.37.0"
```

[The build](build.py) checks the client references, invokes Roslyn, and runs [offline checks](checks/Offline.cs) on synthetic records. It does not download or start the game. The only runtime files are in `dev-0001/ScarletDustAnimationLinks/`: the empty module, `meitou.json` and `NewRoboticLimbsMeitou.dll`. Never ship the compiler outputs, test binaries or client libraries around that folder. The maintainer’s managed build uses the same compiler and tests with workspace-verified paths and a separate output root.

Offline checks cover dependency order, mismatched records, unmodified recipes, house assignment with positive and negative controls and both male and female animation references. They are not evidence of in-game NPC presence, item acquisition, production, combat, visuals, or save compatibility.
