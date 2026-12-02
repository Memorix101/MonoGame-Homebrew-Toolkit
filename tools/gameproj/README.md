# gameproj

Builds the target games without changing them.

- `gameproj.py`: an SDK-style project for a game with an old project file (Visual Studio /
  MonoGame 3.x installer / XNA Game Studio 4.0): the game's `<Compile>` items, its assembly
  name and the defines of the configuration, against `framework/xna` or (`-p:Reference=MonoGame`)
  against MonoGame 3.8 DesktopGL with `tests/reference`. The project path may be a glob (XNA
  project names have spaces, which make cannot pass).
- `contentproj.py`: a `Content.mgcb` for an XNA 4.0 content project (`.contentproj`): same
  importers, processors and parameters, sources where they are (`/build:<abs>;<name>`),
  `/copy` for the files XNA copied to the output; fonts XNA Game Studio installed are looked
  up with `--fonts` and copied next to the MGCB.

The Makefile uses them for `GAME_SRCPROJ_<name>` and `GAME_CONTENTPROJ_<name>`.
