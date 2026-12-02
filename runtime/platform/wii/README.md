# Wii platform layer

Built with devkitPro's devkitPPC and libogc (`PLATFORM=wii`, see docs/building.md). It is adapted
from the Godot Retro Runtime's Wii layer; the mixer is the PSP layer's.

| File | What |
|---|---|
| `wii_system.c` | start-up (libfat for the SD card, the reset and power buttons), time, console output (`MGRT_WII_LOG`: to the debug output, Dolphin's OSREPORT; `MGRT_WII_LOGFILE`: into `log.txt` in the game's folder), the pads (GameCube pad n and Wii Remote n as XNA pad n: the Remote sideways, upright with a Nunchuk, a Classic Controller by its names; Minus is Back, HOME quits; vibration), the first Remote's pointer as the mouse (A left, B right), saves as `save.bin` in the game's folder on the SD card |
| `wii_gx.c` | graphics on GX: quads in screen pixels (the screen is the EFB's 640 x 480, or 640 x 528 with PAL; reported 4/3 as wide and drawn squeezed when the Wii is set to 16:9), black bars around the back buffer, textures rearranged into GX's tiles (RGBA8; RGB565 and RGB5A3 for 16-bit ones) in new memory, freed after the frame that may still read the old one, scissor, clears (a quad that writes colour and the farthest depth), render targets (the EFB in RGBA6 while a target is drawn into, copied into its texture when another one or the screen comes next; the screen's colours copied aside meanwhile and drawn back), the profile overlay (`MGRT_PROFILE`, libogc's 8 x 16 font in a texture); 3D in hardware for the BasicEffect draws the core offers (`mgrt_gfx_draw_3d_direct`: GX's transform and lights, the specular power fitted by GX's attenuation; `MGRT_WII_NO_DIRECT` turns it off), the others from the core's clip-space vertices as (x, y, -w) with a projection that rebuilds z, clipped by GX, with the second texture, the environment sphere map, specular and fog as TEV stages and the alpha test as GX's alpha compare |
| `wii_audio.c` | the shared mixer (`runtime/platform/mgrt_mixer.c`; songs are Ogg Vorbis there, decoded by stb_vorbis in `mgrt_vorbis.c`) on a thread of its own, feeding the audio interface's DMA: 48 kHz stereo, blocks of 1024 frames, three blocks |

Not yet: a USB keyboard, the GameCube build (`-mogc`, no Wii Remote). Saves stay on the SD card:
a program started from the Homebrew Channel has no title of its own to keep saved data under in
the console's memory.
