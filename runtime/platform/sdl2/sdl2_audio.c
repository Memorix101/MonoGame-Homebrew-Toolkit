/* SDL2 sound: the shared mixer (runtime/platform/mgrt_mixer.c; songs are Ogg Vorbis, decoded by
 * stb_vorbis) on an SDL audio device, 48 kHz stereo. SDL asks for samples from a thread of its
 * own (in the browser from the main one); the mixer makes blocks of MGRT_MIXER_FRAMES frames,
 * so what a request leaves over waits for the next. (The mixer locks the device around its
 * state; SDL's lock may be taken again by the thread that holds it, as the callback does.)
 *
 * MGRT_NOAUDIO=1 turns sound off (the framework then plays nothing). */
#include <stdlib.h>
#include <string.h>

#include <SDL.h>

#include "../../core/mgrt_platform.h"
#include "../mgrt_mixer.h"
#include "sdl2_gfx.h"

#define BLOCK_BYTES (MGRT_MIXER_FRAMES * 4)

static SDL_AudioDeviceID g_device;
static int16_t           g_block[MGRT_MIXER_FRAMES * 2];
static int               g_left;   /* bytes of g_block not yet handed out */

static void lock(void) { SDL_LockAudioDevice(g_device); }
static void unlock(void) { SDL_UnlockAudioDevice(g_device); }

static void fill(void *user, Uint8 *stream, int size)
{
    (void)user;
    while (size > 0) {
        int n;
        if (g_left == 0) {
            mgrt_mixer_mix(g_block);
            g_left = BLOCK_BYTES;
        }
        n = size < g_left ? size : g_left;
        memcpy(stream, (const Uint8 *)g_block + (BLOCK_BYTES - g_left), (size_t)n);
        stream += n;
        size -= n;
        g_left -= n;
    }
}

void sdl2_audio_init(void)
{
    SDL_AudioSpec want, have;
    if (getenv("MGRT_NOAUDIO") != NULL) return;
    if (SDL_InitSubSystem(SDL_INIT_AUDIO) != 0) {
        mgrt_plat_log("mgrt: no audio device, sound is off\n");
        return;
    }
    memset(&want, 0, sizeof(want));
    want.freq = 48000;
    want.format = AUDIO_S16SYS;
    want.channels = 2;
    want.samples = MGRT_MIXER_FRAMES;
    want.callback = fill;
    g_device = SDL_OpenAudioDevice(NULL, 0, &want, &have, SDL_AUDIO_ALLOW_FREQUENCY_CHANGE);
    if (g_device == 0) {
        mgrt_plat_log("mgrt: no audio device, sound is off\n");
        return;
    }
    mgrt_mixer_start((uint32_t)have.freq, lock, unlock);
    SDL_PauseAudioDevice(g_device, 0);
}

void sdl2_audio_shutdown(void)
{
    if (g_device == 0) return;
    SDL_CloseAudioDevice(g_device);
    mgrt_mixer_stop();
    g_device = 0;
}
