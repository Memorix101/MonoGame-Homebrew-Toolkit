# MonoGame Homebrew Toolkit

Runs XNA 4.0 and MonoGame games, unchanged C# source included, on hardware .NET never ran on.
The toolkit compiles a game to C and links it against a small runtime with one platform layer
per system. Supported are PC, the browser (Emscripten), Dreamcast, Wii, OG Xbox, PSP and an
SDL2 layer as the base for further ports. Platforms can be extended.

<p align="center">
  <img src="docs/images/monogame_retro_build_pipeline.svg" width="%"> 
  <img src="docs/images/deecy.png" width="49%"> 
  <img src="docs/images/psp_platformer.png" width="49%"> 
  <img src="docs/images/wii_platformer.png" width="49%"> 
  <img src="docs/images/xbox_platformer.png" width="49%"> 
    <img src="docs/images/web_platformer.png" width="49%"> 
</p>


- **mgrtlink** (`tools/translator/mgrtlink`) merges the game with a mini BCL (`framework/bcl`)
  and the XNA framework (`framework/xna`). It turns generic code into plain types and methods,
  and removes code the game cannot reach.
- **IL2C** (`tools/translator/il2c`, vendored from kekyo/IL2C with 67 numbered fixes) turns the
  assembly into portable C with a precise garbage collector.
- **framework/xna** is the MonoGame 3.5 API, written for this runtime. It calls the C core
  through `[DllImport("__Internal")]`.
- **runtime/core** is platform independent: the game loop, the scaling layer, CPU vertex
  shading (with [sh4zam](https://github.com/gyrovorbis/sh4zam)), audio streams and saves.
  **runtime/platform/\<name\>** talks to the hardware through `runtime/core/mgrt_platform.h`.
- **overrides** (`overrides/`, `tools/coverride`) replace single generated C functions with
  hand-optimized C before the game is compiled, for example math on the SH4's vector unit. If
  the C# code changes under an override, the build stops. See
  [docs/c-overrides.md](docs/c-overrides.md).
- **xnapipe** (`tools/xnapipe`) builds content with MonoGame's own content pipeline, then
  bakes it for the platform (textures in PVR formats, ADPCM audio on the Dreamcast).

## What works

| Area | Covered |
|---|---|
| Game loop | `Game`, components, fixed and variable time step, `GameTime`, `GraphicsDeviceManager` |
| 2D | `SpriteBatch` (sorting, blend states, scissor, viewports), `SpriteFont`, `Texture2D` (`GetData`/`SetData`) |
| 3D | `BasicEffect` (three lights, specular, fog, vertex colour, texture), `AlphaTestEffect`, `DualTextureEffect`, `SkinnedEffect` (bones, 1/2/4 weights), `EnvironmentMapEffect` with `TextureCube` (Dreamcast: sphere-map approximation), vertex and index buffers, `Model` from `.x`/`.fbx`/`.obj`, depth, culling |
| Render targets | `RenderTarget2D`, `SetRenderTarget`, `DiscardContents` as in MonoGame |
| Audio | `SoundEffect` (content, PCM, WAV), instances, 3D panning and attenuation, `DynamicSoundEffectInstance`, `Song` and `MediaPlayer` with queues, XACT (`AudioEngine`, `WaveBank`, `SoundBank`, `Cue`, categories, variables; built from the `.xap` project) |
| Input | `GamePad` (capabilities, vibration), `Keyboard`, `Mouse` |
| Content | MonoGame's processors for textures, fonts, audio and models; a game's own pipeline extensions (XNA 4.0 or MonoGame 3.x, e.g. SkinnedModelProcessor or a level format), their output read as XNB: the game's own `ContentTypeReader`s, and readers that mgrtlink generates for built-in and reflectively serialized types |
| Saving | `File`, streams, `BinaryReader`/`Writer`, `IsolatedStorageFile`, XNA `StorageDevice`/`StorageContainer`. Dreamcast: one VMU file per game; PSP: the system's saved data; Wii: a file on the SD card; Xbox: a saved game on the hard disk |
| C# | classes, structs, interfaces, generics, delegates, events, lambdas, LINQ, exceptions, `foreach`, nullable types, multidimensional arrays, string formatting |

Platform details and the remaining gaps are listed in [framework/xna/README.md](framework/xna/README.md);
translator gaps are in [tools/translator/il2c/README.md](tools/translator/il2c/README.md).

## Games checked

The tests compare these games frame by frame with real MonoGame:

| Game | PC | Dreamcast | PSP (PPSSPP) | Wii (Dolphin) | Xbox (xemu) |
|---|---|---|---|---|---|
| Space Invaders (MonoGame, 1920x1080; a 640x480 patch) | identical at frames 60 and 300 | 640x480 version builds | 60 fps | runs | runs (640x480 version) |
| XNA 4.0 Platformer starter kit | identical at frames 10 and 300 | disc image builds | 60 fps | runs | runs |
| 2D Platformer (MonoGame 3.5 + Farseer Physics) | plays; frame-compared with gamepad input | disc image builds | 60 fps (scripted run) | 60 fps (scripted run) | runs |
| XNA Space Patrol (3D) | identical at frames 60 and 240 | runs (640x480 patch); performance work paused | 60 fps (patch) | 60 fps (patch) | runs (patch) |

PSP, Wii and Xbox were checked in emulators only. The SDL2 build and the web build (in Firefox)
pass the PC's tests, these games' frames included.

Where a console needs it, the games stay unchanged and get patches applied to a copy
([games/patches](games/patches/README.md)).

## Getting started

Host: WSL2 or Linux with the .NET 8 SDK, gcc, `libgl-dev` and `libx11-dev`. For the Dreamcast,
you also need KallistiOS in `/opt/toolchains/dc`, for the PSP pspdev, for the Wii devkitPro's
devkitPPC and libogc, for the Xbox nxdk, for the SDL2 build `libsdl2-dev` and `libgles-dev`,
for the browser the Emscripten SDK in `~/emsdk`. Exact versions are in
[docs/building.md](docs/building.md).

```sh
git clone https://github.com/Memorix101/MonoGame-Homebrew-Toolkit.git
cd MonoGame-Homebrew-Toolkit

make raylib sh4zam            # PC libraries into third_party/ (once)
make minizip                  # only if libminizip1t64 is not installed (model import)
games/fetch.sh                # the target games at pinned commits

make run GAME=sprites         # a test game on the PC
make run GAME=platformer      # the XNA Platformer starter kit

source /opt/toolchains/dc/kos/environ.sh
make game GAME=scene3d PLATFORM=dreamcast                  # build/dreamcast/scene3d/scene3d.elf
make game GAME=platformer PLATFORM=dreamcast DC_MEDIA=cd   # a self-booting .cdi
make game GAME=platformer PLATFORM=psp                     # build/psp/platformer/EBOOT.PBP
make stb && make game GAME=platformer PLATFORM=wii         # build/wii/platformer/sd/ (SD card)
make nxdk-gles11 && make game GAME=platformer PLATFORM=xbox  # build/xbox/platformer/platformer.iso
make game GAME=platformer PLATFORM=sdl2                    # build/sdl2/platformer/platformer (SDL2, OpenGL ES 2.0)
make serve GAME=platformer PLATFORM=web                    # build/web/platformer/index.html, on http://localhost:8000/
```

`make game GAME=... DEBUG_LINES=1` builds a variant a debugger steps through in the C# sources.
[docs/building.md](docs/building.md) describes it, the test hooks (`MGRT_FRAMES`, `MGRT_SCREENSHOT`,
`MGRT_PAD`, `MGRT_KEYS`, `MGRT_MOUSE`, ...) and how to run the console builds in an emulator.

## Using it with your own game

Your game stays where it is and is not changed: the toolkit compiles its sources against its
own `Microsoft.Xna.Framework` and puts everything it makes under `build/`. You do not edit the
`Makefile`. You tell it where the game is in a file `local.mk` next to it (not part of the
repository), with a name of your choice:

```make
# local.mk
GAME_SRCPROJ_mygame := /home/me/MyGame/MyGame.csproj   # the game's project
GAME_CONTENT_mygame := /home/me/MyGame/Content         # the folder with Content.mgcb
```

```sh
make run GAME=mygame                    # PC first: build/pc/mygame/
make game GAME=mygame PLATFORM=psp      # then a console: dreamcast, psp, wii, xbox
make serve GAME=mygame PLATFORM=web     # or the browser (sdl2: the host through SDL2)
```

The project may be a MonoGame 3.x project (old Visual Studio format or SDK style) or an XNA 4.0
Windows project; only its source files, defines and assembly name are read. What the other
variables are for:

| Variable (`_<name>` appended) | When you need it |
|---|---|
| `GAME_SRCPROJ` | always: the game's `.csproj` (a glob such as `Game*Windows*.csproj` when the name has spaces) |
| `GAME_CONTENT` | the game has a `Content.mgcb`: its folder |
| `GAME_CONTENTPROJ` | an XNA 4.0 game instead has a `.contentproj`: that file (`GAME_FONTS`: a folder with the `.ttf` files its sprite fonts name) |
| `GAME_PIPELINE` | the content uses the game's own importers or processors: their project |
| `GAME_LIBS`, `GAME_APIREF` | the game uses libraries it only has as DLLs (a physics engine): the DLLs (`?` for a space in a path), and the `MonoGame.Framework.dll` they were built against |
| `GAME_PATCH` | the game needs changes for a console (see below): a patch, applied to a copy of the sources |

What to expect:

- **Something the toolkit does not have** shows up when the game is compiled: the C# compiler
  names the missing type or method. [framework/xna/README.md](framework/xna/README.md) lists
  what exists; custom shaders (`.fx`), threads and reflection do not. To see everything a game
  uses before building it, add it to `tools/scanner/targets.json` and run `make scan`.
- **Start on the PC.** It is the same translated C code as on the consoles, with fast builds,
  screenshots and scripted input (`MGRT_FRAMES`, `MGRT_SCREENSHOT`, `MGRT_PAD`).
- **Consoles have a pad and a small screen.** A game that reads only the keyboard, or draws a
  1920x1080 layout, needs changes: put them into a patch (`diff -ru` of the sources) and name
  it in `GAME_PATCH_<name>`, as the examples in [games/patches](games/patches/README.md) do.
  The screen is 640x480 on the Dreamcast, the Wii and the Xbox (1280x720 on an Xbox set to 720p) and 480x272 on the PSP; other back buffer
  sizes are scaled to fit.
- **Memory.** Only the assets the game loads with `Content.Load` go into the package. The
  Dreamcast has 16 MB, the PSP 64 MB (32 MB on the first model), the Wii 88 MB, the Xbox 64 MB.
- **A hot function** can be replaced by hand-written C without touching the game
  ([docs/c-overrides.md](docs/c-overrides.md)); `MGRT_PROFILE=1` shows where a frame's time goes.

## Tests

```sh
make test     # everything below, plus the API scan of the target games
```

- **Conformance:** `make conformance`, `conformance-save` and `conformance-audio` run the same
  C# program on .NET with real MonoGame and translated, then compare the output line by line.
- **Screenshots:** `make sprites`, `scene3d`, `effects3d`, `envmap3d`, `skinned3d`, `skinnedmodel`, `level` and `targets` compare a frame with one rendered
  by MonoGame (`make reference`).
- **Games:** `make games-test` compares the target games with MonoGame at fixed frames.
- **Garbage collector:** `make gcstress GAME=<name>` collects at every allocation and poisons
  what was freed.
- **API scan:** `make scan` lists every external API a game uses and whether the toolkit has
  it (`tools/scanner`).

## Repository layout

```
framework/bcl        mini base class library (System.*), C#
framework/xna        Microsoft.Xna.Framework.* (MonoGame 3.5 API), C#
runtime/core         platform-independent C runtime
runtime/platform     pc (raylib), sdl2 (SDL2 + OpenGL ES 2.0; the web through Emscripten),
                     dreamcast (KallistiOS), psp (pspdev), wii (libogc), xbox (nxdk)
runtime/third_party  IL2C runtime (patched)
tools/translator     mgrtlink, IL2C
tools/xnapipe        content pipeline front end and platform bakers
tools/coverride      hand-optimized C in place of generated functions
overrides/           those functions: all/ for every game, <game>/ for one
tools/scanner        API scanner for games
tools/gameproj       old-style .csproj / .contentproj conversion
tools/dc             emulator helpers (screenshots of Flycast, PPSSPP, Dolphin, xemu)
tests/               smoke tests, conformance tests, MonoGame reference harness
games/               target games (fetched, never edited) and patches
poc/                 milestone 1 proof of concept and language feature checks
docs/                building, content package format
```

## Third-party code

| What | Licence |
|---|---|
| [IL2C](https://github.com/kekyo/IL2C) (vendored, patched) | Apache-2.0 |
| [raylib](https://www.raylib.com) | zlib |
| [sh4zam](https://github.com/gyrovorbis/sh4zam) | MIT |
| [KallistiOS](https://github.com/KallistiOS/KallistiOS) | KOS licence (BSD-style) |
| [MonoGame](https://monogame.net) (content pipeline, test reference) | MS-PL |
| [Mono.Cecil](https://github.com/jbevain/cecil) | MIT |
