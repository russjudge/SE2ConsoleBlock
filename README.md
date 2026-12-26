# SE2ConsoleBlock

Space Engineers 2 prototype plugin. A tactical table for large grids: a large display on top, a screen
on two opposite sides, and one of your blueprints standing above it as a hologram.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## Try it

1. Unzip anywhere.
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
3. Load a world. In the build menu the Console Block is under Decor > LCDs. Place it on a floor of a powered large grid.
4. Open the terminal, go to the Control page and select the Console Block. Scroll down past the game's own settings,
   and pick a blueprint from the list.

Prefer starting from Steam? Add this to the game's Launch Options instead:
`-plugins:"C:\full\path\to\SE2ConsoleBlock.dll"`

## What it does

- One large-grid block, 1x1x1. The table itself is half as high, and it attaches at the bottom only.
- Recipe: 20 steel plates, 20 construction components, 4 wire, 8 electronic parts, 10 glass. Another 10 construction
  components are optional: the block works without them.
- Table top: a tactical map of what is around the ship. The top of the map is the way the block faces. Range 250 m to 10 km.
  Hostile is red, your own green, others white, unowned grey. Asteroids are hollow brown diamonds, not to scale.
- Side screens: ship status in front, details of the projection at the rear.
- Each of the three screens can show any of these, or be left to the game's own LCD settings.
- The terminal opens from any of the three displays, not from the rest of the block.
- Hologram: choose a blueprint, move it, turn it, and make it smaller. It never gets larger than the blueprint.
- The hologram is for show only. It can't be welded and nothing bumps into it.
- The settings are saved with the world and copied with the block.

## Keys

None.

## Known limits

- Prototype: single player only.
- A very large blueprint takes a while to appear, and again when its size changes. Past 1.5 million triangles the rest is left out;
  the Control page says how many blocks.
- Moving parts of blocks (turret barrels, for example) are not in the hologram.
- The map only shows ships and people the game has loaded.
- Built against Space Engineers 2 4.1.1.97 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\ConsoleBlock\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see
`0Harmony-LICENSE.txt`.

## Build from source

`run-game.ps1` builds, deploys a copy to `bin\Deploy` and launches the game.
`Art\build_console.py` (Blender) makes the model, `Art\ModelBuilder` converts it and `Art\make_definitions.py` writes the
block's definitions.
`package.ps1` makes the shareable zip in `dist\`.
