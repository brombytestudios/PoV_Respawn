![PoV Respawn](https://cdn.hexium.gg/upload/3532/images/f8ea4539be0c5589cadd6c9f.png)

# PoV Respawn

> **Unofficial sub mod** by Valheim_Senfdeckel. It is not part of Path of Valheiman and is not made, supported or endorsed by treextr or by the authors of the other mods it works with.

Mines and dungeons that really respawn on a **dedicated server**. A fix for **OreMines** (blacks7ar) and **MoreDungeonResets** (Loathe); it does not need Path of Valheiman.

## The problem

- **OreMines** resets its mines only on the server or host, and only for mines that are loaded there. A dedicated server loads no areas and has no "morning", and on player PCs the reset stops. The mines never reset.
- **MoreDungeonResets** uses each player's own config (no server sync), and it checks only on the PC that owns the dungeon, which is rarely the player walking in.

## What it does

- **Dungeons:** replaces MoreDungeonResets' check and uses its own reset. After a dungeon has loaded, the player's PC waits a moment and for ownership, then resets it when the last reset is at least 7 days ago, no player is inside and nothing in it belongs to another player. **A tombstone inside blocks the reset** until it is picked up. Above-ground places (camps, villages) are never reset.
- **Mines:** when a player's PC loads an OreMines mine and owns it, it resets it after 7 days if nobody is inside (a mine that was never reset is reset on its first visit): veins are rolled again with OreMines' own chance (at most one per spot, no doubles), guard spawners of dead guards are renewed.
- The server decides all values; the players' configs of MoreDungeonResets and OreMines do not matter for this. Every reset is written to the player log.

## Installation

Install with a mod manager (for example Gale), or put the DLL into `BepInEx/plugins/Valheim_Senfdeckel-PoV_Respawn/`.

**Install on the server and on every player.** The resets run on the players' PCs; the server sends the values (Jötunn, admin only). We recommend `Enable Mine Reset = Off` in OreMines, because its own reset never works on a dedicated server.

## Configuration

`BepInEx/config/senfdeckel.povrespawn.cfg` (the descriptions in the file are in German for now):

| Section | Setting | Default | Meaning |
|---|---|---|---|
| 1 - Dungeons | Enabled | true | Reset dungeons |
| 1 - Dungeons | Interval days | 7 | In-game days between resets |
| 1 - Dungeons | Excluded dungeons | empty | Dungeon generators that never reset, e.g. `DG_Hildir_Cave,DG_Hildir_ForestCrypt,DG_Hildir_PlainsFortress` |
| 1 - Dungeons | Protect tombstones | true | No reset while a tombstone is inside |
| 2 - Mines | Enabled | true | Reset OreMines mines |
| 2 - Mines | Interval days | 7 | In-game days between resets |
| 3 - Technik | Owner wait seconds | 30 | How long a player's PC waits for ownership after loading (5 to 300) |
| 3 - Technik | Load settle seconds | 10 | Seconds after loading before a reset, so that all objects inside have arrived (0 to 60) |

## Compatibility

- Requires Jötunn. Made for OreMines 1.2.1 and MoreDungeonResets 1.0.0; each part does nothing without its mod.
- Version 1.0.0 runs on our dedicated server since 2026-12-05, from 2026-12-07 with Path of Valheiman 7.2.1 and 7.3.0 and, since 2026-12-09 (our Version 3.0.0), with 7.5.1. Mines and dungeons were tested in detail with an automated run as host (13 of 13 checks); two players at the same mine at once and logging in right next to a mine are not tested yet.

## Credits

- [OreMines](https://valheim.hexium.gg/mods/blacks7ar/OreMines) by blacks7ar and [MoreDungeonResets](https://valheim.hexium.gg/mods/Loathe/MoreDungeonResets) by Loathe. This is an **unofficial fix**, not affiliated with or endorsed by either author. It ships none of their code and hooks into them at runtime.
- Icon rendered with the author's own tools.

## Download

Releases are on Hexium: https://valheim.hexium.gg/mods/Valheim_Senfdeckel/PoV_Respawn

## Building

C# 5, compiled with `csc` from .NET Framework 4 by the `Build-*.ps1` script in this repository. The script expects a
local Valheim dedicated server with BepInEx (and Path of Valheiman where needed) in a `server` folder next to the
`Tools` folder this project came from; adjust the paths to build elsewhere. Offline tests, where present, are in `test/`.

## License

All rights reserved. The source is published for reading and reference; no permission is granted to copy, modify or
redistribute it. See `LICENSE`.
