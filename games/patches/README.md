# Patches for variants of the target games

The clones in `games/` are never changed. A variant (`GAME_PATCH_<name>` in the `Makefile`)
applies a patch to a copy of the game's sources under `build/games/<name>/src` and builds that.

| Patch | Variant | What it changes |
|---|---|---|
| `platformer2d.patch` | `platformer2d` | The 2D Platformer reads only the keyboard: `Core/GamePadInput.cs` returns a keyboard state with the keys the gamepad stands in for (D-pad/stick = arrows, A = Space and Enter, Start = Enter, B/Back = Escape); `Menu`, `GameUI` and `Player` use it instead of `Keyboard.GetState()`. |
| `spaceinvaders640.patch` | `spaceinvaders640` | Space Invaders with a 640x480 back buffer: the game screen (its 640x480 viewport) fills the screen, the 1920x1080 arcade cabinet frame is not loaded or drawn. For the consoles' 640x480 output, where the original shows the game area at a third of its size. |
| `spacepatroldc.patch` | `spacepatroldc` | XNA Space Patrol for the Dreamcast: a 640x480 back buffer instead of 1280x720; the gamepad as well as the keyboard (A or right trigger = W, left stick / D-pad = A, D, Up, Down); `Entity.CalculateBoundingBox` finds the min/max of a model's vertices once per model instead of copying all vertices out of the vertex buffers in every update (same boxes; the original did 20,000 vertices and ~1 MB of garbage per update, 47 ms per update on the Dreamcast). |
