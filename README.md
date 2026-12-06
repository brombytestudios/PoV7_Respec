# PoV7 Respec

> **Unofficial sub mod** by Valheim_Senfdeckel. It is not part of Path of Valheiman and is not made, supported or endorsed by treextr or by the authors of the other mods it works with.

Client plugin that, once per character, resets the passive tree on the first spawn under Path of Valheiman 7 and puts the jewels and gems back into your inventory.

## Features

- Runs once per character on the first spawn under PoV 7 or later. Under PoV 6 it does nothing.
- Resets the passive tree through PoV's own free respec. The ascendancy stays, and so do level, XP and bonus points.
- Jewels from the tree sockets (including cluster jewel ring sockets) go into your inventory first, then the sockets are emptied. If a socket cannot be emptied, its jewel stays and the step is retried on the next spawn.
- Gems from the skill board are put into your inventory through PoV's own delivery queue.
- Optionally resets the crafting tree as well (off by default).
- Talks to PoV only through reflection and Harmony.

## Requirements

- Valheim with BepInEx.
- Path of Valheiman 7.x (hard dependency).

Unofficial add-on for Path of Valheiman by treextr, not affiliated with or endorsed by treextr. It ships no Path of Valheiman code or graphics and hooks into PoV at runtime.

## Installation

Put the DLL into `BepInEx/plugins/PoV7_Respec/`.

Client only, because characters are stored on the player's side. It does nothing on the server.

## Configuration

`BepInEx/config/senfdeckel.pov7respec.cfg` (descriptions in the file are in German):

| Section | Setting | Default | Meaning |
|---|---|---|---|
| General | Enabled | true | Reset once per character on the first spawn under PoV 7 |
| General | ResetCraftTree | false | Also reset the crafting tree once |

## Building

C# 5, compiled with `csc` from .NET Framework 4 via `Build-PoV7Respec.ps1`. The script expects a local Valheim dedicated server with BepInEx and PoV next to the Tools folder; adjust the paths to build elsewhere. A test project is in `test/`.

## License

All rights reserved. The source is published for reading and reference; no permission is granted to copy, modify or redistribute it.
