# Target games

Fetched by `./fetch.sh` at pinned commits; the clones are git-ignored and never edited.

| Game | Repository | Commit | Project used |
|---|---|---|---|
| XNA Platformer sample | SimonDarksideJ/XNAGameStudio | `d1f023e` (2025-11-14) | `Samples/Platformer_4_0/Platformer/Platformer/Platformer (Windows).csproj` and `Content/Content.contentproj` (the original XNA 4.0 starter kit; sparse checkout of that folder). Also `Samples/SkinningSample_4_0`: its SkinnedModelProcessor and runtime types for `make skinnedmodel` (MS-PL; its dude.fbx is FBX 6.1, which MonoGame 3.8 cannot import, so the test uses a generated model), and `Samples/Spacewar_4_0/Content/Audio`: the XACT project and waves for `make xact` |
| (fonts, reference) | Memorix101/UnityXNA | `4af5227` (2023-04-20) | `Assets/Resources/Content/Fonts/Pericles.ttf`: the font XNA Game Studio installed, which the Platformer's `Hud.spritefont` names; UnityXNA's framework is a reference |
| Space Invaders | Memorix101/space_invaders_project | `915743b` (2026-08-05) | `monogame_space_invaders-desktop/monogame_desktopgl_space_invaders.csproj` (only this folder, in `games/monogame_space_invaders-desktop`) |
| 2D Platformer | Memorix101/MonoGame_2DPlatformer | `18e879b` (2016-02-27) | `MonoGame_2DPlatformer.csproj` (+ `Libs/Debug/FarseerPhysics MonoGame.dll`, `DebugView MonoGame.dll`) |
| XNA Space Patrol (3D) | the author's own MonoGame 3.8 project (no public repository; copied into `games/XNA_SpacePatrol` without bin/obj) | - | `XNA_SpacePatrol.csproj` (SDK project: tools/gameproj compiles all its .cs files and copies the .lvl it marks `CopyToOutputDirectory`); Kenney space kit .obj models (CC0) |
