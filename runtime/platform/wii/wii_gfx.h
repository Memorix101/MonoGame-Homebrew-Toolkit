/* What the parts of the Wii platform layer need from each other: wii_system.c (start-up,
 * input, saves) starts the graphics (wii_gx.c) and the sound (wii_audio.c). */
#ifndef WII_GFX_H
#define WII_GFX_H

#include <stdbool.h>

bool wii_gfx_init(void);
void wii_gfx_shutdown(void);

void wii_audio_init(void);
void wii_audio_shutdown(void);

#endif
