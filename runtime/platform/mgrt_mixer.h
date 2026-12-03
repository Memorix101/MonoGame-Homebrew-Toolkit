/* The sound mixer shared by the PSP, Wii and Xbox layers (mgrt_mixer.c): it implements the mgrt_aud_*
 * functions of mgrt_platform.h; the platform plays what mgrt_mixer_mix makes, from a thread of
 * its own. */
#ifndef MGRT_MIXER_H
#define MGRT_MIXER_H

#include <stdbool.h>
#include <stdint.h>

#define MGRT_MIXER_FRAMES 1024   /* frames of a block (stereo) */

/* Sound is on, mixed at `rate` Hz; lock/unlock guard the mixer's state between the platform's
 * audio thread and the game's thread. */
void mgrt_mixer_start(uint32_t rate, void (*lock)(void), void (*unlock)(void));
void mgrt_mixer_stop(void);
/* The next MGRT_MIXER_FRAMES frames, 16-bit stereo interleaved, in the CPU's byte order. */
void mgrt_mixer_mix(int16_t *block);

#endif
