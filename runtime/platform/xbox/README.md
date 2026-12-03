# Xbox platform layer

Built with nxdk (`PLATFORM=xbox`, see docs/building.md). Graphics go through
[nxdk-gles11](https://github.com/Ryzee119/nxdk-gles11), an OpenGL ES 1.1 implementation on
nxdk's pbkit, compiled into the game from the pinned copy `make nxdk-gles11` fetches; the mixer
is the one the PSP and Wii layers use too.

| File | What |
|---|---|
| `xbox_system.c` | the program's `main` inside an exception handler (a crash is written to the log with its address and the return addresses, to be looked up in `build/xbox/<game>/<game>.map`), time, console output (`MGRT_XBOX_LOG`: to the Super I/O chip's first serial port, which xemu offers with `-device lpc47m157 -serial ...`; `MGRT_XBOX_LOGFILE`: into `D:\log.txt`, for a game started from the hard disk, flushed line by line), the pads through nxdk's SDL (controller n as XNA pad n; White and Black are the shoulders; vibration), saves as `save.bin` on the hard disk in `E:\UDATA\<id>\000000000001\` with the two files the dashboard reads the names from (the id is made from the game's name: every XBE cxbe writes has the same title id) |
| `xbox_gl.c` | graphics on OpenGL ES 1.1: quads in screen pixels, batched (1280 x 720 where the console offers 720p, an HD AV pack with 720p switched on in the dashboard, unless built with `MGRT_XBOX_NO_720P`; else 640 x 480, which nxdk makes 480p by the same settings, reported 4/3 as wide and drawn squeezed when the console is set to widescreen), black bars around the back buffer, textures as RGBA8 or, baked with `XBOX_TEXTURES=16`, as RGB565, ARGB1555 or ARGB4444, which stay 16 bits in the NV2A's memory (the library swizzles them; the pinned copy takes 16-bit pixels as they are, so the package's NV2A layout goes in under OpenGL's names for its own), scissor, clears, render targets (a texture on a framebuffer object with a depth buffer of its own; read back from the library's own memory, since `glReadPixels` reads the screen only), the profile overlay (`MGRT_PROFILE`, nxdk's 8 x 16 font in a texture); 3D in hardware: a BasicEffect draw the core offers (`mgrt_gfx_draw_3d_direct`: lit without vertex colours, or unlit; no fog) goes to the NV2A as it is, the game's vertices through OpenGL's arrays, World, View and Projection as its matrices, BasicEffect's lights as OpenGL's with the specular added after the texture (the half vector from the direction from the draw's centre to the eye, exact there; a specular power above 128 is 128; `XBOX_DEFS=-DMGRT_XBOX_NO_DIRECT` turns it off). Every other draw is shaded by the core: its clip-space vertices as they are (x, y, z, w) with a projection that only turns the depth range, clipped by the NV2A, with the second texture, specular, the environment sphere map with its specular and fog as passes over the surface and the alpha test as OpenGL's |
| `xbox_audio.c` | the shared mixer (`runtime/platform/mgrt_mixer.c`; songs are Ogg Vorbis, decoded by stb_vorbis in `mgrt_vorbis.c`) on nxdk's AC97 driver: 48 kHz stereo, blocks of 1024 frames, two kept waiting behind the one that plays. A thread watches the analog output's registers and hands over the next block; SDL's audio device is not used, because nxdk's driver waits for the S/PDIF output as well, which xemu does not run |
| `xbox_libc.c` | what nxdk's C library only has as stubs or leaves out: `strtod`/`strtof` and the wide versions, the wide integer conversions, and `snprintf`'s `%e` and `%f`, all exact (checked against glibc with two million random values on the PC); `exp2f` (a stub: the mixer's pitch) and `pow` (nxdk's keeps the result in a float, which stb_vorbis's setup does not survive; whole exponents are multiplied out) |
| `xbox_stdio.h` | included before every source of the build (`-include`): points those names, `printf`/`putchar` (nxdk's stdout leads nowhere) and `main` at the files above |

Two things about nxdk-gles11 the layer works around: its start state says face culling is off
without telling the GPU (the layer switches it on and off once), and it draws into a framebuffer
object's texture top row first, as into the screen (so targets need no flip).
A third is about its staging arena, where it copies a draw's vertex arrays for the NV2A: before
each draw the layer starts the data on a page of its own (in xemu a draw now and then got the
vertices that had been at that place before, when two draws shared a page: sprites missing or
misplaced for a frame) and starts the arena again itself, after `glFinish`, with a margin (the
library compares the unrounded size with the room left and then allocates the size rounded up
to 32 bytes; where that decides, the draw is dropped).

Not yet: 1080i, a USB keyboard or
mouse, memory units for saves.

In xemu, "Hard FPU emulation" rounds some single-precision divisions down; with it on, the audio
conformance test differs from .NET in one line (a duration one tick short). The tests ran with
`hard_fpu = false`.
