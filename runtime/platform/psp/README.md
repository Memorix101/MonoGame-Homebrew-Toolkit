# PSP platform layer

Built with pspdev (`PLATFORM=psp`, see docs/building.md). It is adapted from the Godot Retro
Runtime's PSP layer.

| File | What |
|---|---|
| `psp_system.c` | start-up (module info, HOME button exit callback, 333 MHz), time, console output (`MGRT_PSP_LOGFILE`: into `log.txt` instead), the pad (face buttons as the Xbox pad's, Select as Back, L/R shoulders, the analog stick), saves as the system's saved data (`sceUtilitySavedata` auto load/save, `PSP/SAVEDATA/MGRT<n>SAVE0`; `save.bin` in the game's folder when the utility fails) |
| `psp_gu.c` | graphics on the GU: batched 2D quads, RGBA8 or 16-bit (`PSP_TEXTURES=16`: 5650/5551/4444, red and blue swapped into the GU's order at load) textures swizzled into video memory (main memory when full), scissor, clears (sprites in the GU's clear mode over the rectangle, ignoring the scissor as MonoGame's Clear), render targets (unswizzled textures in video memory as the draw buffer; alpha through the stencil channel; `GetData` finishes the list, waits and starts a new one), the profile overlay (`MGRT_PROFILE`: text in a texture with libpspdebug's font, drawn by the GU); 3D: BasicEffect draws that need no clipping transformed and lit by the GU (`mgrt_gfx_draw_3d_direct`, `MGRT_PSP_NO_DIRECT` turns it off for comparisons), the others from the core's clip-space vertices (see docs/building.md) with CPU clipping and extra passes. New pixels for a texture changed within a frame go into new memory, and the old memory is freed after the frame: the GU may still read it, and a list cannot be waited for before it is finished |
| `psp_audio.c` | the shared mixer (`runtime/platform/mgrt_mixer.c`: sound effects with loop region, pitch and pan, one song, PCM or Ogg Vorbis, streams) on a thread of its own, into one hardware channel (44.1 kHz stereo, 1024 frames per block) |

Not yet: the keyboard and mouse (the PSP has neither), and vibration.
