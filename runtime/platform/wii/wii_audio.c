/* Wii sound: the shared mixer (runtime/platform/mgrt_mixer.c) in a thread of its own, into
 * blocks the audio interface plays by DMA (48 kHz stereo, 16-bit big-endian, blocks of 1024
 * frames: 21 ms). The interface asks for the next block when it starts one (its DMA callback);
 * the thread mixes the block after that meanwhile. */
#include <string.h>

#include <gccore.h>

#include "../../core/mgrt_platform.h"
#include "../mgrt_mixer.h"
#include "wii_gfx.h"

static mutex_t g_lock = LWP_MUTEX_NULL;
static lwpq_t  g_wake = LWP_TQUEUE_NULL;
static lwp_t   g_thread = LWP_THREAD_NULL;
static volatile bool g_running;
static bool    g_audio;

/* Blocks in sequence: block n is g_blocks[n % BLOCKS]. The interface plays g_current and has
 * g_queued next (g_current + 1, or g_current again when the mixer is behind); the mixer has
 * made all before g_produced and stays less than BLOCKS ahead of g_current. */
#define BLOCKS 3
static int16_t           g_blocks[BLOCKS][MGRT_MIXER_FRAMES * 2] __attribute__((aligned(32)));
static volatile uint32_t g_current, g_queued, g_produced = 1;

static void lock(void) { LWP_MutexLock(g_lock); }
static void unlock(void) { LWP_MutexUnlock(g_lock); }

/* The interface started a block: queue the next mixed one (or play the same again when the
 * mixer is behind) and wake the mixer. */
static void dma_done(void)
{
    g_current = g_queued;
    if (g_produced > g_current + 1) g_queued = g_current + 1;
    AUDIO_InitDMA((u32)g_blocks[g_queued % BLOCKS], sizeof(g_blocks[0]));
    LWP_ThreadSignal(g_wake);
}

static void *audio_thread(void *arg)
{
    (void)arg;
    while (g_running) {
        if (g_produced - g_current < BLOCKS) {
            int16_t *block = g_blocks[g_produced % BLOCKS];
            mgrt_mixer_mix(block);
            DCFlushRange(block, sizeof(g_blocks[0]));
            g_produced++;
        } else {
            LWP_ThreadSleep(g_wake);
        }
    }
    return NULL;
}

void wii_audio_init(void)
{
    AUDIO_Init(NULL);
    AUDIO_SetDSPSampleRate(AI_SAMPLERATE_48KHZ);
    memset(g_blocks, 0, sizeof(g_blocks));
    DCFlushRange(g_blocks, sizeof(g_blocks));
    if (LWP_MutexInit(&g_lock, false) != 0 || LWP_InitQueue(&g_wake) != 0) {
        mgrt_plat_log("mgrt: no audio thread, sound is off\n");
        return;
    }
    g_running = true;
    mgrt_mixer_start(48000, lock, unlock);
    if (LWP_CreateThread(&g_thread, audio_thread, NULL, NULL, 64 * 1024, 80) != 0) {
        g_running = false;
        mgrt_mixer_stop();
        mgrt_plat_log("mgrt: no audio thread, sound is off\n");
        return;
    }
    g_current = g_queued = 0;
    g_produced = 1;   /* block 0: silence */
    AUDIO_RegisterDMACallback(dma_done);
    AUDIO_InitDMA((u32)g_blocks[0], sizeof(g_blocks[0]));
    AUDIO_StartDMA();
    g_audio = true;
}

void wii_audio_shutdown(void)
{
    if (!g_audio) return;
    mgrt_mixer_stop();
    AUDIO_StopDMA();
    AUDIO_RegisterDMACallback(NULL);
    g_running = false;
    LWP_ThreadSignal(g_wake);
    LWP_JoinThread(g_thread, NULL);
    g_audio = false;
}

