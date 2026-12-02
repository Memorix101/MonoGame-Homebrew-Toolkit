/* PSP sound: the PSP plays what a program hands it in blocks of samples, so the shared mixer
 * (runtime/platform/mgrt_mixer.c) runs in a thread of its own that feeds one output channel
 * (44.1 kHz stereo, blocks of 1024 frames: 23 ms), as in the Godot Retro Runtime's
 * psp_system.c. */
#include <pspaudio.h>
#include <pspkernel.h>
#include <pspthreadman.h>

#include "../../core/mgrt_platform.h"
#include "../mgrt_mixer.h"
#include "psp_gfx.h"

static bool    g_audio;
static SceUID  g_lock = -1;
static int     g_channel = -1;
static volatile bool g_running;

static void lock(void) { if (g_lock >= 0) sceKernelWaitSema(g_lock, 1, NULL); }
static void unlock(void) { if (g_lock >= 0) sceKernelSignalSema(g_lock, 1); }

static int audio_thread(SceSize args, void *argp)
{
    static int16_t blocks[2][MGRT_MIXER_FRAMES * 2] __attribute__((aligned(64)));
    int            which = 0;
    (void)args; (void)argp;
    while (g_running) {
        int16_t *block = blocks[which];
        mgrt_mixer_mix(block);
        sceAudioOutputPannedBlocking(g_channel, PSP_AUDIO_VOLUME_MAX, PSP_AUDIO_VOLUME_MAX, block);
        which ^= 1;
    }
    return 0;
}

void psp_audio_init(void)
{
    int thread;
    g_channel = sceAudioChReserve(PSP_AUDIO_NEXT_CHANNEL, MGRT_MIXER_FRAMES, PSP_AUDIO_FORMAT_STEREO);
    if (g_channel < 0) {
        mgrt_plat_log("mgrt: no audio channel, sound is off\n");
        return;
    }
    g_lock = sceKernelCreateSema("mgrt_audio", 0, 1, 1, NULL);
    g_running = true;
    mgrt_mixer_start(44100, lock, unlock);
    thread = sceKernelCreateThread("mgrt_audio", audio_thread, 0x12, 0x10000, PSP_THREAD_ATTR_USER, NULL);
    if (thread < 0) {
        mgrt_mixer_stop();
        sceAudioChRelease(g_channel);
        g_channel = -1;
        return;
    }
    sceKernelStartThread(thread, 0, NULL);
    g_audio = true;
}

void psp_audio_shutdown(void)
{
    if (!g_audio) return;
    mgrt_mixer_stop();
    g_running = false;
    sceKernelDelayThread(50000);
    sceAudioChRelease(g_channel);
    g_audio = false;
}

