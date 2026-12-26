# Change log

What changed with each commit, newest first. Changes that are not in a commit yet are under "Not committed yet".

## Not committed yet

First version, tested in the game by the user on 2026-12-25.

- Console Block: large grid, 1x1x1, a table half as high, attached at the bottom only, with its own model, icon and recipe.
- Tactical map on the table top, ship status and projection details on the two side screens. Each screen can be changed.
- Hologram of a blueprint above the table: choose, move, turn, scale down. For show only.
- Settings on the terminal's Control page, saved with the world.
- `launch.cmd`, and scripts to build, deploy and package it.

Not tested in the game yet:

- The terminal opens only when the player looks at one of the three displays, not anywhere on the block. Only the display
  looked at lights up.

Changed after the first test, and approved by the user:

- The two side displays are higher and lean back 45 degrees, with their top edge slightly above the tabletop. They are
  as wide as before and about a quarter lower.
- To stay within half a block, the tabletop is 6 cm lower. Its display is shorter between the two side displays:
  2.2 x 1.6 m instead of 2.2 x 2 m.
- Ship status and projection details are in two columns on the side displays, so the text stays the same size.
