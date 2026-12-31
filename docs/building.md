# Building

Host: WSL2 (Ubuntu 24.04) on Windows, repository on the Linux file system.

## Versions (as checked)

| What | Version | Notes |
|---|---|---|
| .NET SDK | 8.0.428 | user-local in `~/.dotnet` (`dotnet-install.sh --channel 8.0`) is fine |
| gcc (PC) | 13.3.0 (Ubuntu) | plus `libgl-dev libx11-dev` |
| raylib | 6.0, `raylib-6.0_linux_amd64` | `make raylib`, checked against its SHA-256 |
| sh4zam | 0.11 (`4fb8aa0`) | math (runtime/core/mgrt_3d.c, the Dreamcast's PVR code). Dreamcast: kos-ports (`make install clean` in `$KOS_PORTS/sh4zam` updates it; KOS puts it on the paths, the build adds `-lsh4zam`). PC: `make sh4zam` fetches the whole library at the commit in the `Makefile` into `third_party/sh4zam` and builds its portable C back-end with the game. Its `AGENTS.md` rules apply (no copied routines, no non-SH4 fallback, GNU C11) |
| libminizip | Ubuntu `libminizip1t64` | needed by Assimp (models in xnapipe and MGCB): installed, or `make minizip` (fetches the package without installing it; xnapipe loads it from its directory, `make reference` puts that directory on `LD_LIBRARY_PATH`) |
| KallistiOS | v2.3.0, `14bc62b6` (2026-07-08), sh-elf-gcc 16.1.0 | `/opt/toolchains/dc` |
| pspdev | allegrex gcc 15.2 (`~/pspdev`, build.txt of 2026-05) | PSP: `psp-config` and `psp-gcc` on the PATH (`export PATH=$HOME/pspdev/bin:$PATH`); the PSP SDK's GU, audio, ctrl and power libraries |
| devkitPro (Wii) | devkitPPC gcc 16.2.0, libogc 3.2.1 (`wii-dev`, `/opt/devkitpro`) | Wii: devkitPro's pacman (`sudo dkp-pacman -S wii-dev`; its installer comes from apt.devkitpro.org, which refuses command-line downloads: fetch `install-devkitpro-pacman` with a browser). The build finds it in `/opt/devkitpro` (or `DEVKITPRO`) |
| nxdk (Xbox) | `29638d0` (2026-06-05), clang 18.1.3 and lld | Xbox: built with its SDL (`make NXDK_SDL=y` in one of its samples builds the libraries, cxbe and extract-xiso). The build finds it in `NXDK_DIR`, `~/nxdk/nxdk` or `~/nxdk` |
| nxdk-gles11 | `8e451fa` (with its arena submodule `30a1d31`) | Xbox: OpenGL ES 1.1 on nxdk's pbkit. `make nxdk-gles11` fetches it at the commits in the `Makefile` into `third_party/nxdk-gles11`; it is compiled into the game |
| SDL2 | 2.30.0 (Ubuntu `libsdl2-dev`), Mesa's `libGLESv2` (`libgles-dev`) | `PLATFORM=sdl2`: found with `sdl2-config` |
| Emscripten | 5.0.0 (emsdk `latest` of 2026-12-11), its SDL2 port | `PLATFORM=web`: `git clone https://github.com/emscripten-core/emsdk ~/emsdk && cd ~/emsdk && ./emsdk install latest && ./emsdk activate latest`. The build calls `~/emsdk/upstream/emscripten/emcc` (or under `EMSDK`); the first build fetches and builds the SDL2 port |
| Firefox | 162.0 | `make web-test` runs the web builds in it, headless |
| stb_vorbis | stb `6b5799b` | SDL2, web, Wii, Xbox, PSP (long songs): decodes the songs. `make stb` fetches `stb_vorbis.c` at the commit in the `Makefile` into `third_party/stb` |
| IL2C | `e9ee18f1` (devel, 2022), vendored and patched | `tools/translator/il2c`, `runtime/third_party/il2c` |
| Mono.Cecil | 0.11.4 | mgrtlink, mgrtscan, IL2C |
| Roslyn | Microsoft.CodeAnalysis.CSharp 4.8.0 | mgrtscan |
| MonoGame (API reference) | 3.5 (`games/MonoGame_2DPlatformer/Libs/MonoGame.Framework.dll`) | scanner, enum values |

## Once

```
make raylib            # raylib for the PC build into third_party/
make minizip           # libminizip for Assimp (models), unless libminizip1t64 is installed
make sh4zam            # sh4zam for the PC, SDL2, web, PSP, Wii and Xbox builds into third_party/ (the Dreamcast uses kos-ports)
make stb               # stb_vorbis for the SDL2, web, PSP, Wii and Xbox builds into third_party/
make nxdk-gles11       # nxdk-gles11 for the Xbox build into third_party/
games/fetch.sh         # the target games at their pinned commits (for make scan)
```

## Targets

```
make                                       # tools: IL2C, mgrtlink, mgrtscan, mini BCL
make game GAME=hello                       # translate and build a game for the PC
make run GAME=hello                        # ... and run it
source /opt/toolchains/dc/kos/environ.sh
make game GAME=hello PLATFORM=dreamcast    # build/dreamcast/hello/hello.elf
make game GAME=hello PLATFORM=psp          # build/psp/hello/EBOOT.PBP (+ data/content.xpk next to it)
make game GAME=platformer PLATFORM=psp PSP_TEXTURES=16   # 16-bit textures: build/psp-tex16/platformer
make game GAME=platformer PLATFORM=xbox XBOX_TEXTURES=16 # 16-bit textures: build/xbox-tex16/platformer
make game GAME=hello PLATFORM=wii          # build/wii/hello/sd/: apps/hello/boot.dol, meta.xml, data/
make game GAME=hello PLATFORM=xbox         # build/xbox/hello/hello.iso (and disc/: default.xbe, data/)
make game GAME=hello PLATFORM=sdl2         # build/sdl2/hello/hello (SDL2 and OpenGL ES 2.0, the PC's package)
make game GAME=hello PLATFORM=web          # build/web/hello/index.html, .js, .wasm, .data
make serve GAME=hello PLATFORM=web         # ... and a web server for it (PORT=8000)
make test PLATFORM=sdl2                    # the tests with the SDL2 build instead of the PC's
make web-test                              # the tests with the web build in headless Firefox (WEB_TESTS="sprites xact")
make poc                                   # milestone 1 proof of concept and feature checks
make smoke                                 # milestone 3 smoke test (PC, screenshot check)
make conformance                           # math types vs. real MonoGame 3.5 (milestone 4)
make conformance-save                      # saving (File, IsolatedStorage, Storage) vs. .NET + MonoGame 3.5
make conformance-audio                     # audio sizes, states, buffer queues vs. MonoGame 3.8.1
make run GAME=audio                        # a tone from DynamicSoundEffectInstance, a chime from PCM
make input                                 # mouse (MGRT_MOUSE script), SetPosition, pad capabilities vs. tests/smoke/InputGame/expected.txt
make sprites                               # SpriteBatch/SpriteFont screenshot vs. tests/expected (milestone 5)
make scene3d                               # BasicEffect 3D screenshot vs. tests/expected (MonoGame)
make effects3d                             # AlphaTestEffect and DualTextureEffect vs. MonoGame
make skinned3d                             # SkinnedEffect vs. MonoGame
make envmap3d                              # EnvironmentMapEffect, TextureCube (code and DDS) vs. MonoGame
make xact                                  # XACT with the Spacewar sample's project (states, with and without sound)
make skinnedmodel                          # skinned model via XNA's SkinnedModelProcessor vs. MonoGame
make level                                 # a game's own importer/processor/writer/reader vs. MonoGame
make override-new GAME=x FUNC=name         # hand-optimize a generated C function (docs/c-overrides.md)
make reference GAME=sprites REF_FRAMES=10  # tests/expected/sprites-10.png from real MonoGame 3.8 (needs a display)
make run GAME=spaceinvaders                # Space Invaders, unchanged (1920x1080, the window is fitted to the monitor)
make run GAME=spaceinvaders640             # the 640x480 variant (games/patches/spaceinvaders640.patch)
make game GAME=spaceinvaders640 PLATFORM=dreamcast
make run GAME=platformer                   # XNA 4.0 Platformer starter kit (games/XNAGameStudio)
make game GAME=platformer PLATFORM=dreamcast DC_MEDIA=cd   # build/dreamcast-cd/platformer/platformer.cdi
make games-test                            # target games vs. real MonoGame (tests/games_test.sh)
make gcstress GAME=platformer              # GC at every allocation, collected objects poisoned
make scan                                  # API scan of the target games -> build/scan/
make test                                  # poc + smoke + conformance(-save, -audio) + input + xact + sprites + scene3d + effects3d + envmap3d + skinned3d + skinnedmodel + level + targets + games-test + scan
```

A game is listed in the `Makefile`, or for your own games in `local.mk` next to it (included
when it exists, not in the repository; paths may be absolute, see the README), as
`GAME_PROJ_<name>` (an SDK project that references `framework/xna` itself, as the tests do) or
`GAME_SRCPROJ_<name>` (an old-style MonoGame 3.x project: `tools/gameproj/gameproj.py`
generates an SDK project that compiles the unchanged sources with their defines), and
`GAME_CONTENT_<name>`, the directory of its `Content.mgcb`, or `GAME_CONTENTPROJ_<name>`, an
XNA 4.0 `.contentproj` that `tools/gameproj/contentproj.py` turns into one
(`GAME_FONTS_<name>`: where to find fonts XNA Game Studio installed). `GAME_PIPELINE_<name>` is the
game's content pipeline extension project (custom importers and processors; built by
`tools/gameproj/pipelineproj.py` against MonoGame 3.8.1). `GAME_PATCH_<name>` makes a
variant: the patch is applied to a copy of the sources under `build/games/<name>/src`; the
clone in `games/` is never changed. Pipeline:

```
game.csproj --Roslyn--> game.dll + Mgrt.Framework.dll
  --mgrtlink (--lib mini BCL, --lib framework, --entry)--> one assembly, no generics
  --IL2C--> build/games/<game>/gen/  (C, the same for every platform)
  --gcc / kos-cc + runtime/core + runtime/platform/<platform> + IL2C runtime--> executable

Content.mgcb --xnapipe (MonoGame importers/processors + the platform's baker)--> content.xpk
```

The order of the steps: mgrtlink `--assets-only` lists the assets the game loads; xnapipe builds
them, along with the reader names of its XNB content (`readers.txt`); then mgrtlink links the
game with readers for that content (`--readers`); IL2C translates.

The PC reads `content.xpk` from `MGRT_DATA` (`make run` sets it). The Dreamcast build links it
into the ELF as a romdisk (`/rd`, everything in RAM: small games, a bare ELF in an emulator),
or with `DC_MEDIA=cd` puts it on a self-booting disc image made by `mkdcdisc` (`/cd`, read
when an asset is loaded): `build/dreamcast-cd/<game>/<game>.cdi`. The reference builds use
the Debug configuration; the reference harness makes MonoGame deterministic (one Update per
frame).

## Debugging in the C# sources

`DEBUG_LINES=1` (`make game GAME=sprites DEBUG_LINES=1`) builds a variant whose generated C says
which C# line every statement comes from: IL2C writes `#line` directives from the PDBs'
sequence points (`--debug=full`), mgrtlink keeps the points of the methods it copies from the
mini BCL and the framework, and tools/translator/line_reset.py ends each method's reach, so C
without source lines stays C. The variant has its own directories (`build/games/<game>/gen-lines`,
`build/<platform>-lines/<game>`) and is built with `-g`.

```
make game GAME=sprites DEBUG_LINES=1
MGRT_DATA=build/pc-lines/sprites/data gdb ./build/pc-lines/sprites/sprites
(gdb) break Game1.cs:64      # then run, next, step (into framework/xna/...), bt
```

Locals have their C# names; IL2C's temporaries (`stack3_4__`) show too, and with the PC's `-O1`
some are optimized out. On a console the same build turns an address (a crash report, a profile)
into a C# line: the Xbox's log gives addresses that
`llvm-dwarfdump --lookup=0x<address> build/xbox-lines/<game>/<game>.exe` looks up (not
`addr2line`, which finds the function but no line in that file). Compiler messages of this
variant point at the C# files as well, which is why it is not the default; the hand-written C
overrides match both variants.

## Test hooks

`MGRT_FRAMES=n` quits after n frames, `MGRT_SCREENSHOT=file.png` saves the last of them (PC).
`make smoke` uses both. `MGRT_NOAUDIO=1` turns sound off (PC), `MGRT_SEED=n` seeds `new Random()`
(fixed under `MGRT_FRAMES`), `MGRT_WINDOW=WxH` sets the PC window size, `MGRT_PAD=a-b:bits;...`
holds XNA `Buttons` bits on pad 0 in frames a..b (`MGRT_PAD=60-75:4096` presses A),
`MGRT_KEYS=a-b:k,k;...` holds XNA `Keys` (`MGRT_KEYS=20-22:13` presses Enter), for input tests.
The consoles have no environment: there the pad script is built in,
`PSP_DEFS="-DMGRT_PAD_SCRIPT='\"20-22:4096;60-900:8\"'"` (likewise `WII_DEFS` and `XBOX_DEFS`).
`MGRT_SAVE=path` sets the PC's save file (default: `save.bin` next to the data directory,
`build/pc/<game>/save.bin`); delete it to start without saves. On the Dreamcast the saves are a
file on the first VMU, named after the game (`MGRT_GAME_NAME`, at most 12 capitals), with a
VMS header; it is written once per frame when something changed (a VMU write takes about a
second).

## PSP

`PLATFORM=psp` links the game as a PRX and packs `EBOOT.PBP` (psp-fixup-imports, psp-prxgen,
mksfoex, pack-pbp). The package goes into `data/` next to it: copy both into a folder under
`ms0:/PSP/GAME/`, or start the EBOOT in PPSSPP from anywhere (the folder is the current
directory). `PSP_DEFS=-DMGRT_PSP_LOGFILE` writes the console output into `log.txt` there instead
of the debug output. `PSP_DEFS=-DMGRT_PROFILE` draws the profile over the frames.
`PSP_TEXTURES=16` bakes the textures in 16-bit formats (the Dreamcast's choice: RGB565 without
alpha, ARGB1555 when the alpha is almost only 0 or 255, ARGB4444 otherwise; the runtime swaps red
and blue into the GU's order when it loads them): half the texture memory, more of it in video
memory, for 5 or 4 bits per colour (into `build/psp-tex16/`). The default stays RGBA8.
sh4zam is the pinned copy with its portable C back-end, as on the PC.

The platform layer (`runtime/platform/psp/`): the screen is 480 x 272, and the core's scaling layer
fits the back buffer into it (black bars at the sides of a 5:3 game). Textures are RGBA8, swizzled, in
video memory while it has room. 3D in hardware: a BasicEffect draw (`mgrt_gfx_draw_3d_direct`:
lit without vertex colours, or unlit; no fog) whose bounding box lies inside near, far and the
guard band goes to the GU as it is, with World, View and Projection, BasicEffect's lights as GU
lights and the GU's culling; the CPU only repacks the vertices. The GU's specular has its viewer
at infinity, so the lighting space is turned per draw to put the eye's direction from the draw's
centre on that axis (exact at the centre). Every other draw is shaded by the core: its clip-space
vertices go to the GU as (x, y, w) with
a projection that rebuilds z (the GU corrects the texture perspective). Triangles are cut on the
CPU at near, far and a guard band. Specular, the second texture, the environment sphere map and
fog are extra passes; the alpha test is the GU's own, with every compare function. Sound is the
mixer shared with the Wii (`runtime/platform/mgrt_mixer.c`) on a thread of its own: voices, the
song and the streams, 44.1 kHz stereo. A song longer than 4 MB as PCM is baked as Ogg Vorbis and
decoded by stb_vorbis (`make stb`) 1024 frames at a time while it plays (short ones stay PCM, which
costs the CPU nothing). Saves are the system's saved
data (`sceUtilitySavedata`, automatic load and save without its dialog):
`PSP/SAVEDATA/MGRT<5 digits from the title>SAVE0/DATA.BIN`, listed in the XMB under the game's
title; `save.bin` in the game's folder only when the utility fails (and it is read when there is
no saved data yet). Render targets are textures in video memory the GU draws into (unswizzled, at
least 64 pixels wide, the screen's depth buffer, so a target taller than 272 has no depth); their
alpha is the GU's stencil channel, set by Clear and made 255 by every pixel drawn (MonoGame would
blend it). The profile (`MGRT_PROFILE`) is a texture with the debug screen's 8 x 8 font, drawn
by the GU over each frame (PPSSPP does not show what the CPU writes into a frame buffer). sh4zam is built with `SHZ_TLS_MODEL=0`: its
portable back-end otherwise keeps the matrix in pthread keys, a `pthread_getspecific` per vertex,
which made 3D four times slower.

PPSSPP (Windows, `E:\Emulator\PSP\ppsspp_1.20.4\PPSSPPWindows64.exe <EBOOT.PBP>`; the screenshot
script is `tools/dc/flycast_shot.ps1 -proc PPSSPPWindows64`). Its "Texture filtering: Nearest"
setting overrides the game's linear filtering.

## Wii

`PLATFORM=wii` builds an ELF with devkitPPC and makes it `boot.dol` (elf2dol). The output is the
content of an SD card: `build/wii/<game>/sd/apps/<game>/` with `boot.dol` and a `meta.xml` (what
the Homebrew Channel lists) and `data/content.xpk`. The runtime reads the package from
`sd:/apps/<game>/data` and keeps the saves in `sd:/apps/<game>/save.bin`.
`WII_DEFS=-DMGRT_WII_LOG` sends the console output to the debug output (Dolphin's log, channel
OSREPORT), `WII_DEFS=-DMGRT_WII_LOGFILE` into `log.txt` in the game's folder, and
`WII_DEFS=-DMGRT_PROFILE` draws the profile over the frames. sh4zam is the pinned copy with its
portable C back-end and `SHZ_TLS_MODEL=0`, as on the PSP; songs need stb_vorbis (`make stb`).

The Wii is big-endian. The package is baked in its byte order (the loader never swaps, see
[package-format.md](package-format.md)), models included (each vertex element turned round).
What a game hands over as `byte[]` is little-endian as on .NET (`SoundEffect` and
`DynamicSoundEffectInstance` PCM: the core swaps the samples), and its `Color` and `uint` values
are native (`Texture2D.SetData/GetData` with `Color[]`, vertex colours, `Byte4` blend indices:
the core reads them in that order). `BitConverter`, `BinaryReader/Writer`, the save block and
XNB readers work byte by byte and give the same bytes as on .NET.

The platform layer (`runtime/platform/wii/`): GX draws into its own 640 x 480 buffer (640 x 528
on a 50 Hz PAL television), which is copied out to the television once a frame. A Wii set to a
16:9 television stretches every picture: the screen is then reported as 853 x 480 and drawn
squeezed, so games keep their shape. The core's scaling layer fits the back buffer into it; the
bars around it are black. Textures arrive as RGBA8 rows (the baker) and are rearranged into GX's
tiles when they are loaded. 3D in hardware: a BasicEffect draw the core offers
(`mgrt_gfx_draw_3d_direct`: lit without vertex colours, or unlit; no fog) goes to GX as it is,
World View as its position matrix, the projection in GX's form (perspective or orthographic,
else the core shades it), BasicEffect's lights as GX lights (diffuse on colour 0, specular on
colour 1, emissive + ambient and the specular added by TEV stages); the CPU only hands the
vertices over. The specular's half vector comes from the direction from the draw's centre to the
eye (exact there), and GX has no specular power: its attenuation x² / (k0 + (1 - k0) x²) is
fitted to x^power. `WII_DEFS=-DMGRT_WII_NO_DIRECT` turns it off. Every other draw is shaded by
the core: its clip-space vertices go to GX as
(x, y, -w) with a projection that rebuilds z (z is affine in w; an orthographic draw goes in as
x, y, z), and GX clips and corrects the texture perspective itself. The second texture, the
environment sphere map, specular and fog are TEV stages of the same draw; the alpha test is GX's
alpha compare. Render targets: the EFB is the only thing GX draws into, so a target's pixels are
in the EFB (format RGBA6) while it is drawn into and copied into its texture when another target
or the screen comes next; the screen's colours are copied aside meanwhile and drawn back (its
depth is cleared). Sound is the mixer shared with the PSP on a thread of its own, 48 kHz stereo into the audio
interface's DMA; songs are Ogg Vorbis (as on the PC: a song of minutes as PCM would not fit into
the 88 MB), decoded by stb_vorbis a block at a time while they play. Input: pad n is the
GameCube pad in port n and Wii Remote n together (the Remote sideways on its own, upright with a
Nunchuk, a Classic Controller by its names; Minus is Back, HOME quits); vibration on both. The
first Wii Remote's pointer is the mouse (A left, B right; not checked in Dolphin).

Dolphin (Windows, `E:\Emulator\Dolphin-x64\Dolphin.exe`), started with a user folder of its own
(`-u`), so the settings and controllers of the installed Dolphin stay untouched, and the SD
folder synced as the card for one run (`-C` does not save the setting):

```
Dolphin.exe -u C:\...\wii\user -b -C Dolphin.Core.WiiSDCard=True -C Dolphin.Core.WiiSDCardEnableFolderSync=True
  -C Dolphin.General.WiiSDCardSyncFolder=C:\...\wii\sd -C Dolphin.General.WiiSDCardPath=C:\...\wii\sd.raw
  -e C:\...\wii\sd\apps\<game>\boot.dol
```

In that user folder: `Config/Dolphin.ini` with `[Analytics] PermissionAsked = True` (else a
question stops the start), `Config/Logger.ini` with `OSREPORT = True`, `WriteToFile = True`
(the output is then in `Logs/dolphin.log`; Dolphin reads it as Shift-JIS, so UTF-8 text has to be
turned back), and `Config/GFX.ini` with `[Hacks] EFBToTextureEnable = False`: by default Dolphin
keeps EFB copies only as textures, and `GetData` of a render target then reads zeros (real
hardware writes them to memory). The card is synced back to the folder when the program ends by
itself (`exit`), not when Dolphin is killed. The screenshot script is
`tools/dc/flycast_shot.ps1 -proc Dolphin`.

## SDL2 and the web

`PLATFORM=sdl2` builds the game on SDL2 and OpenGL ES 2.0 (runtime/platform/sdl2) for the host:
`build/sdl2/<game>/<game>`, run like the PC build (`MGRT_DATA`, the test hooks). It reads the
PC's package and uses the mixer the consoles use. Its purpose is to be the base for what SDL2
runs on: `SDL2_CC`, `SDL2_CFLAGS` and `SDL2_LIBS` set another compiler and SDL2. `MGRT_GL=es3`,
`es2` or `gl` picks the context (default: the first of these that the system gives).

`PLATFORM=web` builds that layer with Emscripten: `build/web/<game>/index.html` with `index.js`,
`index.wasm` and `index.data` (the package, which the page loads into its virtual file system
before the program starts). Browsers load these over HTTP only: `make serve GAME=<game>
PLATFORM=web` builds and serves the directory on `http://localhost:8000/` (`PORT=`); for a web
site, copy the four files. The page is Emscripten's default one (a canvas and the program's
output under it). The game's loop is not changed: the build uses Asyncify, and the end of a
frame waits for the browser's next one. Saves are kept in the browser's IndexedDB, per site.
Sound starts with the first key, click or button (browsers do not let a page play before). The
page's query string is the program's environment: `index.html?MGRT_PROFILE=1&MGRT_NOAUDIO=1`.
`WEB_DEFS` adds compiler options. The memory grows as needed from 64 MB.

`make web-test` (after `make test`, for the conformance references) runs the PC's tests on the
web builds: tests/web_run.py serves a build, opens it in headless Firefox (`FIREFOX=` for
another binary) with the test's environment in the query string, and the page posts what the
program printed and the last frame back.

## Xbox

`PLATFORM=xbox` builds an XBE with nxdk (clang and lld; cxbe makes `default.xbe`) and a disc
image with extract-xiso: `build/xbox/<game>/<game>.iso`, and its content in `disc/`
(`default.xbe`, `data/content.xpk`), for a folder on the hard disk (not tried). The runtime
reads the package from `D:\data` (the folder the XBE was started from) and keeps the saves as a
saved game on the hard disk, `E:\UDATA\<id>\000000000001\save.bin`, with the two files the
dashboard reads the names from (the id is made from the game's name: every XBE cxbe writes has
the same title id). `XBOX_DEFS=-DMGRT_XBOX_LOG` sends the console output to the first serial port
of the Super I/O chip, `XBOX_DEFS=-DMGRT_XBOX_LOGFILE` into `D:\log.txt` (a folder on the hard
disk only: a disc cannot be written; flushed line by line, so it is there after a hang), and `XBOX_DEFS=-DMGRT_PROFILE` draws the profile over the
frames. sh4zam is the pinned copy with its portable C back-end and `SHZ_TLS_MODEL=0`, as on the
PSP and the Wii; songs need stb_vorbis (`make stb`). A crash (a CPU exception) is written to the
log with its address and the return addresses, to be looked up in `build/xbox/<game>/<game>.map`.

nxdk is clang with a Windows target and a small C library (pdclib). IL2C takes its GCC paths
(fix 74 in [tools/translator/il2c/README.md](../tools/translator/il2c/README.md)), and the
platform layer has what the library only has as stubs that stop in an assertion, or gets wrong:
`strtod`/`strtof` and the wide versions, `snprintf`'s `%e` and `%f`, `exp2f`, and `pow` (see
[runtime/platform/xbox/README.md](../runtime/platform/xbox/README.md)). The stack is 1 MB.

The platform layer (`runtime/platform/xbox/`): graphics are OpenGL ES 1.1 through nxdk-gles11
on the NV2A. The screen is 1280 x 720 where the console offers 720p (an HD AV pack and 720p
switched on in the dashboard; `XBOX_DEFS=-DMGRT_XBOX_NO_720P` keeps it out), else 640 x 480,
which nxdk makes 480p by the same settings; there a console set to widescreen stretches the
picture, so the screen is then reported as 853 x 480 and drawn squeezed. Textures are RGBA8, or with `XBOX_TEXTURES=16` the 16-bit formats (the
Dreamcast's choice per image, which are the NV2A's own; they stay 16 bits in its memory, which
is the console's 64 MB: platformer2d's package is 33 MB instead of 60 MB). 3D in hardware: a BasicEffect draw
the core offers (lit without vertex colours, or unlit; no fog) goes to the NV2A as it is, with
BasicEffect's lights as OpenGL's (the specular's half vector from the direction from the draw's
centre to the eye, as on the PSP and the Wii); `XBOX_DEFS=-DMGRT_XBOX_NO_DIRECT` turns it off.
Every other draw is shaded by the core: its clip-space vertices go to the NV2A as they are
(x, y, z, w), which clips and corrects the texture perspective; the second texture, specular, the environment sphere map with its specular and fog
are passes over the surface, the alpha test is OpenGL's. Render targets are textures on
framebuffer objects. Sound is the mixer shared with the PSP and the Wii, 48 kHz stereo on nxdk's
AC97 driver; songs are Ogg Vorbis, decoded by stb_vorbis while they play. Input: controller n is
XNA pad n through nxdk's SDL (White and Black are the shoulders; vibration). Not yet: 1080i, a USB keyboard or mouse, saves on
memory units.

xemu (Windows, `E:\Emulator\Xbox\xemu\xemu.exe`), started with a configuration of its own
(`-config_path`), so the settings, the hard disk image and the EEPROM of the installed xemu stay
untouched (copies of the last two are named in that file):

```
xemu.exe -config_path C:\...\xbox\xemu.toml -dvd_path C:\...\xbox\<game>.iso
  -device lpc47m157 -serial file:C:\...\xbox\serial.txt
```

`-device lpc47m157 -serial ...` gives the machine the Super I/O chip whose serial port
`MGRT_XBOX_LOG` writes to. `-s` adds a gdb stub (`target remote <host>:1234`, architecture
i386) for a program that hangs without a crash. In the configuration: `[general] show_welcome =
false`, `skip_boot_anim = true`, and `[perf] hard_fpu = false`: with xemu's hard FPU emulation
some single-precision divisions are rounded down (6400 / 64000 gives the float below 0.1), which
shows as one differing line in audiotest. xemu does not run the AC97's S/PDIF output, which
nxdk's SDL audio device waits for; the platform layer's own output does not. The screenshot
script is `tools/dc/flycast_shot.ps1 -proc xemu`.

## Dreamcast emulators

The Linux Flycast AppImage is not reliable under WSL. Use the Windows builds:

- **Flycast** (`flycast-dev.exe`): start it with the `.elf` (from WSL with interop:
  `./flycast-dev.exe 'C:\...\hello.elf' &`; WSL's `timeout` does not stop the Windows process,
  `taskkill.exe /IM flycast-dev.exe /F` does). With `Debug.SerialConsoleEnabled = yes` the
  serial output (printf) appears in the separate window "Flycast Serial Output", not on
  stdout and not in `flycast.log`.
- newlib buffers `stdout` fully on the Dreamcast; the runtime flushes after each line.
- `tools/dc/flycast_shot.ps1` takes a screenshot of the Flycast window from WSL
  (`powershell.exe -ExecutionPolicy Bypass -File 'C:\...\flycast_shot.ps1' -out 'C:\...\shot.png'`;
  copy it to the Windows file system first). The serial window stayed empty here.
- Flycast: render targets need the OpenGL renderer, or Vulkan with "Render to Texture Buffer"
  off (Vulkan with it on stops with "Vulkan system error"); without that option Flycast does not
  write render targets into the emulated video memory, so `GetData` of a target reads black.
  For one run: `flycast-dev.exe -config config:pvr.rend=0 ...` (OpenGL). On the Dreamcast a
  `GetData` of a target in the very first frame still reads black.
- Profiling: `MGRT_PROFILE=1` (PC) or `DC_DEFS=-DMGRT_PROFILE` (Dreamcast) shows a line over the
  game every 30 frames or 2 s: fps, ms per frame, the longest frame (max), and the parts: game (update, draw calls,
  SpriteBatch), shade (the core's vertex work), pvr/submit (the platform), gc (time and number
  of collections), wait (for the GPU), vertices and primitives per frame. On the PC the 60 fps
  limit is counted as game. Flycast's timing is its own model of the SH4; compare builds in it,
  not with hardware. `-DMGRT_PROFILE_DETAIL` adds x1 and x2: the core's time to transform and
to light.
- `make game ... PLATFORM=dreamcast DC_DEFS=-DMGRT_DC_FBLOG` prints the console output (and
  CPU exceptions and failed KallistiOS asserts, as one line each) into the frame buffer: what a
  game says before it stops is readable on the screen.
- Deecy did not start a bare `.elf` with `-g`; it probably needs a disc image (`mkdcdisc`).

WSL interop must be registered to start Windows programs from WSL. With `systemd=true` in
`/etc/wsl.conf` it can get lost; fix:
`echo ":WSLInterop:M::MZ::/init:PF" | sudo tee /usr/lib/binfmt.d/WSLInterop.conf` and
restart WSL.

## What was checked

`DEBUG_LINES=1` (2026-12-31): sprites on the PC stops at a breakpoint on `Game1.cs:64` in gdb,
`next` goes through the C# lines, `step` enters `framework/xna/MonoGame/Vector2.cs`, and the
backtrace names C# files; its frame 10 and the platformer's compare as the normal builds do,
whose generated C is unchanged. The Xbox build's `Game1.Draw` address resolves to `Game1.cs`
line 60. Not run on a console or in an emulator.

SDL2 and the web (2026-12-11): `make test PLATFORM=sdl2` passes on the host (WSLg, Mesa), and
`make web-test` passes in headless Firefox 162: mathtest, savetest (two starts of the page, the
save in IndexedDB in between) and audiotest give the same output as .NET, input and xact their
expected output, and hello, sprites, scene3d, effects3d, envmap3d, skinned3d, skinnedmodel,
level, targets and the four games' frames compare with MonoGame's within the PC's limits. Not
checked by a test: sound as it is heard, game controllers, the frame pacing on a real screen,
other browsers.

Xbox (xemu 0.8.139, hard FPU off; real hardware not checked): savetest (two starts, the saved
game on the hard disk image in between), mathtest and audiotest give the same output as .NET;
hello, sprites, targets (`GetData` reads {255, 255, 0, 255}), scene3d, effects3d, envmap3d,
skinned3d, skinnedmodel and level look like the Wii's and the MonoGame frames (the 3D ones at
another moment of their animation); input sees the pad xemu offers; audio (20 buffers a second,
3 pending, as on the PC) and xact give the PC's states. Games: spaceinvaders640, platformer,
platformer2d (with its song) and spacepatroldc run and look right, with sound (heard in xemu by
the user); sprites, platformer and platformer2d look right with `XBOX_TEXTURES=16` (the
platformer's backgrounds with the bands of 16 bits); sprites, targets, scene3d, platformer and
spacepatroldc also ran at 720p, sprites and targets with the console set to widescreen at 480
lines (drawn squeezed, for the television to stretch) (xemu with
`[sys] avpack = 'hdtv'` and an EEPROM copy with 480p and 720p switched on); spacepatroldc looks
the same lit by the NV2A and by the core; scene3d's lit, textured cube with specular (its angle
fixed for the comparison) differs by at most 30 of 255 on the face with the highlight, which
is the centre-to-eye half vector. Started from a folder on the hard disk (copied there from a
disc and launched by a small nxdk program), savetest gives the same lines in `log.txt` as on
the serial port and sprites finds its package and keeps its `log.txt` when xemu is killed.
xemu's timing is not the console's: no speed claims for the hardware.

Wii (Dolphin 2606a, Direct3D 11, the console set to 16:9; real hardware not checked):
savetest (two runs, `save.bin` on the SD card in between), mathtest and audiotest give the same
output as .NET; hello, sprites, targets (`GetData` reads {255, 255, 0, 255}), scene3d, effects3d,
envmap3d, skinned3d, skinnedmodel (a model with its XNB tag) and level look like the MonoGame
frames (the 3D ones at another moment of their animation). Games: spaceinvaders and platformer
run and look right; platformer2d reaches its menu with its song as Ogg Vorbis (63 MB package;
as PCM it was 124 MB and the song did not fit into memory); spacepatroldc runs at 60 fps in
Dolphin (`MGRT_PROFILE`: about 6,000 vertices; shaded by the core 10 ms of shading, with GX's
transform and lighting 0 ms and 1.3 ms to hand the vertices over, the same picture). Sound has not been listened
to. Dolphin's timing is its own model of the Broadway: no speed claims for the hardware.

PSP (PPSSPP 1.20.4; real hardware not checked): hello, sprites (textures, fonts, blend modes),
scene3d (lighting, texture, vertex colours, fog, depth, translucency, lines), effects3d (every
alpha test, depth with an orthographic projection, dual texture), envmap3d and targets (render
targets 2D and 3D, scissor, Clear in a viewport, `GetData` of a target) run at 60 fps in the
emulator and look like the PC frames. savetest (two runs, the saved data in between) gives the
same output as .NET. Games: platformer (backgrounds wider than 512 drawn from
two texture pages) and spaceinvaders (1920x1080, the arcade frame in pages) run at 60 fps and
look like the MonoGame frames; spacepatroldc runs at 60 fps (`MGRT_PROFILE`, the heaviest view:
8,900 vertices, 3D on the CPU 3.7 ms, game 5.2 ms; shaded by the core, `MGRT_PSP_NO_DIRECT`,
30 fps with shade 7.6 ms and submit 5.5 ms since the core drops unseen triangles before
lighting, 14 ms and 9.6 ms before) and looks like the frames of the core's own shading; spacepatrol
(unpatched) is held back by the GC of its per-update vertex copies, as on the Dreamcast. These
are emulator timings: PPSSPP does not model the Allegrex's timing, hardware numbers pending.
platformer2d (its song as Ogg Vorbis: 58 MB package, 119 MB with PCM, which did not fit) plays
at 60 fps with a scripted run (game 6 ms per frame; a spike of about 150 ms every few seconds
together with two collections). Before IL2C fix 73 the Allegrex computed every float operation
in software doubles: an update took 11 ms, the game ran at 30 fps, and XNA's fixed time step,
catching up, made frames of up to 750 ms.


| Build | PC | Flycast (Windows) | Hardware |
|---|---|---|---|
| poc / features (milestone 1) | ok | poc ok (Linux Flycast) | - |
| hello (milestone 3) | ok, `make smoke` | ok: clear colour, 59.9 fps, serial output | - |
| mathtest (milestone 4) | ok, `make conformance` | built, not run yet | - |
| savetest (saving) | ok, `make conformance-save`: identical to .NET | writes and lists its VMU file in a run (Flycast); that the file survives a Flycast restart could not be checked (Flycast loses the directory entry) | - |
| audiotest (audio API) | ok, `make conformance-audio`: identical to MonoGame 3.8.1 (3.5's audio needs OpenTK), with and without sound hardware | - | - |
| audio (DynamicSoundEffectInstance, SoundEffect from PCM) | ok: 20 buffers a second, 3 pending; not checked by ear | runs at 59.8 fps, 3 buffers pending (the screen shows the count); not checked by ear | - |
| input (mouse, capabilities, vibration) | ok, `make input`: scripted mouse in a 2x window comes back in back buffer pixels, `SetPosition` round trip (expected output written by us, no MonoGame reference) | 60 fps; capabilities right for the standard pad (no Back, no right stick), rumble pack detected; vibration and mouse not checked by hand | - |
| sprites (milestone 5) | ok, `make sprites`: identical to MonoGame | built, not run yet | - |
| spaceinvaders (1920x1080, unchanged) | ok, `make games-test`: frames 60/300 identical to MonoGame; sound not checked by ear | not built (the arcade frame needs too much memory) | - |
| spaceinvaders640 | ok, identical to MonoGame | built (romdisk ELF 11.8 MB; CDI 9.5 MB), not run yet | - |
| platformer2d (2D Platformer + Farseer, gamepad patch) | ok, plays (menu, physics, coins); `make games-test` compares a pad-scripted frame with a runtime screenshot (MonoGame cannot run it on Linux: Windows paths); `make gcstress` ok | CDI built (content on disc, the 2048x3456 tile atlas in 8 pages), not run yet | - |
| platformer (XNA 4.0 starter kit) | ok, frames 10/300 identical to MonoGame (largest difference 1); `make gcstress` ok | CDI built (17.7 MB, content on disc), not run yet | - |
| targets (render targets, scissor, Clear in a viewport) | ok, `make targets`: identical to MonoGame | ok in Flycast (OpenGL), as on the PC, letterboxed; no flicker | - |
| level (a game's own importer, processor, writer, reader; texture built by the processor) | ok, `make level`: identical to MonoGame | built | - |
| skinnedmodel (XNA SkinnedModelProcessor, SkinningData Tag, AnimationPlayer) | ok, `make skinnedmodel`: frame 40 like MonoGame (0.34% of the pixels differ, on side faces seen edge-on); `make gcstress` ok | ok: animated, 59.8 fps | - |
| xact (XACT: Spacewar's .xap, cues, categories, variables) | ok, `make xact`: the same states with and without sound hardware (expected output written by us; MonoGame cannot build XACT on Linux); not checked by ear | see below | - |
| envmap3d (EnvironmentMapEffect, TextureCube from code and from a DDS) | ok, `make envmap3d`: identical to MonoGame | runs, 60 fps: a sphere-map approximation that looks like the PC frame, without the specular term | - |
| skinned3d (SkinnedEffect) | ok, `make skinned3d`: identical to MonoGame | ok: looks like the PC frame, 59.9 fps | - |
| effects3d (AlphaTestEffect, DualTextureEffect) | ok, `make effects3d`: identical to MonoGame | runs (59.9 fps); dual texture looks like the PC frame; alpha test works (checked with a fixed reference) but the test scene uses several references in a frame, which the PVR cannot (one per frame), and its orthographic projection has no depth test on the PVR (1/w) | - |
| scene3d (BasicEffect, buffers, depth, fog) | ok, `make scene3d`: identical to MonoGame | ok (romdisk ELF): looks like the PC frame (lighting, specular, fog, depth, culling, translucency, lines), 59.8 fps | - |
| spacepatrol (3D, .obj models) | ok, `make games-test`: frames 60/240 identical to MonoGame (1280x720 via `ApplyChanges`) | CDI runs, 0.2 fps at first (GC, the game's per-update vertex copies); see spacepatroldc | - |
| spacepatroldc (640x480, gamepad, bounding boxes once) | ok | CDI: 40 fps in Flycast (shade 15.3 ms: 5.6 ms to transform 5,700 vertices, the rest to light the 2,700 of visible triangles; PVR 5.3 ms, game 4.2 ms, GC 0). Before the core dropped unseen triangles ahead of the lighting: 33 fps, shade 17.7 ms, PVR 9 ms; Flycast does not model the SH4's caches and pipeline, hardware numbers pending | not yet |
