/* Xbox sound: the shared mixer (runtime/platform/mgrt_mixer.c) on nxdk's AC97 driver
 * (hal/audio.h): 48 kHz stereo, 16 bits, blocks of 1024 frames (21 ms).
 *
 * Not SDL's audio device: nxdk's driver calls back when a block has left both the analog and
 * the S/PDIF output, and xemu does not run the S/PDIF one, so that callback never comes there.
 * A thread keeps the analog output's queue filled instead: the codec's own registers say which
 * block it plays (CIV) and which is the last it was given (LVI). */
#include <string.h>

#include <SDL.h>
#include <hal/audio.h>
#include <xboxkrnl/xboxkrnl.h>

#include "../../core/mgrt_platform.h"
#include "../mgrt_mixer.h"
#include "xbox_gfx.h"

#define BLOCK_BYTES (MGRT_MIXER_FRAMES * 4)
#define BLOCKS      4   /* the ring: one playing, AHEAD waiting, one being mixed */
#define AHEAD       2   /* blocks kept waiting behind the one that plays (43 ms) */

extern AC97_DEVICE ac97Device;

static SDL_mutex   *g_lock;
static SDL_Thread  *g_thread;
static volatile int g_run;
static bool         g_audio;
static uint8_t     *g_block[BLOCKS];

static void lock(void) { SDL_LockMutex(g_lock); }
static void unlock(void) { SDL_UnlockMutex(g_lock); }

/* Blocks the codec still has to play after the current one; none when it has run dry. */
static int waiting(void)
{
    volatile uint8_t *bus = (volatile uint8_t *)ac97Device.mmio;
    const uint8_t     current = bus[0x114], last = bus[0x115];
    const uint16_t    status = *(volatile uint16_t *)(bus + 0x116);
    if (status & 1u) return -1;   /* halted: everything it was given is played */
    return (int)((last - current) & 31u);
}

static int feed(void *user)
{
    int next = 0;
    (void)user;
    while (g_run) {
        if (waiting() < AHEAD) {
            mgrt_mixer_mix((int16_t *)g_block[next]);
            XAudioProvideSamples(g_block[next], BLOCK_BYTES, FALSE);
            next = (next + 1) % BLOCKS;
        } else {
            SDL_Delay(4);
        }
    }
    return 0;
}

void xbox_audio_init(void)
{
    int i;
    g_lock = SDL_CreateMutex();
    for (i = 0; i < BLOCKS; i++) {
        g_block[i] = (uint8_t *)MmAllocateContiguousMemoryEx(BLOCK_BYTES, 0, 0xFFFFFFFF, 0, PAGE_READWRITE | PAGE_WRITECOMBINE);
        if (g_block[i] != NULL) memset(g_block[i], 0, BLOCK_BYTES);
    }
    if (g_lock == NULL || g_block[BLOCKS - 1] == NULL || g_block[0] == NULL) {
        mgrt_plat_log("mgrt: no memory for the sound output, sound is off\n");
        return;
    }
    XAudioInit(16, 2, NULL, NULL);
    mgrt_mixer_start(48000, lock, unlock);
    g_run = 1;
    g_thread = SDL_CreateThread(feed, "audio", NULL);
    if (g_thread == NULL) {
        g_run = 0;
        mgrt_mixer_stop();
        mgrt_plat_log("mgrt: the sound thread did not start, sound is off\n");
        return;
    }
    XAudioPlay();
    g_audio = true;
}

void xbox_audio_shutdown(void)
{
    if (!g_audio) return;
    g_run = 0;
    SDL_WaitThread(g_thread, NULL);
    XAudioPause();
    mgrt_mixer_stop();
    g_audio = false;
}
