/* Audio natives of the core: SoundEffect / SoundEffectInstance and Song / MediaPlayer
 * (framework/xna/Audio, framework/xna/Media) on top of the platform's mgrt_aud_* functions.
 *
 * Sound effects are handed to the platform once (it copies them into its sound memory) and
 * the asset is freed. Songs stay in memory while they are loaded, because the platform
 * streams them from the asset. */
#include <stdlib.h>
#include <string.h>

#include "mgrt_core.h"
#include "mgrt_package.h"
#include "mgrt_platform.h"

#define MGRT_MAX_SONGS 32

static void *g_songs[MGRT_MAX_SONGS];
static int32_t g_song_playing = -1;

static MgrtAudioAsset *read_audio(int32_t asset, uint8_t type)
{
    uint32_t size;
    MgrtAudioAsset *a;

    if (mgrt_package_type(asset) != type) return NULL;
    a = (MgrtAudioAsset *)mgrt_package_read(asset, &size);
    if (a == NULL) return NULL;
    if (size < sizeof(MgrtAudioAsset) || a->data_size > size - sizeof(MgrtAudioAsset)) {
        mgrt_plat_log("mgrt: broken audio asset\n");
        free(a);
        return NULL;
    }
    return a;
}

/* Returns the platform's sound handle (>= 0), or -1 (no such asset; or no sound hardware,
 * then -2: the framework plays nothing but keeps going). */
int32_t mgrt_sound_load(int32_t asset, int32_t *duration_ms)
{
    MgrtAudioAsset *a = read_audio(asset, MGRT_ASSET_SOUND);
    uint32_t sound;

    if (a == NULL) return -1;
    *duration_ms = (int32_t)a->duration_ms;
    sound = mgrt_aud_sound_load(a);
    free(a);
    return sound == MGRT_NONE32 ? -2 : (int32_t)sound;
}

void mgrt_sound_unload(int32_t sound)
{
    if (sound >= 0) mgrt_aud_sound_unload((uint32_t)sound);
}

int32_t mgrt_sound_play(int32_t sound, float volume, float pitch, float pan, int32_t loop)
{
    uint32_t voice;

    if (sound < 0) return -1;
    voice = mgrt_aud_play((uint32_t)sound, volume, pitch, pan, loop != 0);
    return voice == MGRT_NONE32 ? -1 : (int32_t)voice;
}

void mgrt_voice_stop(int32_t voice)
{
    if (voice >= 0) mgrt_aud_voice_stop((uint32_t)voice);
}

void mgrt_voice_pause(int32_t voice, int32_t paused)
{
    if (voice >= 0) mgrt_aud_voice_pause((uint32_t)voice, paused != 0);
}

void mgrt_voice_set(int32_t voice, float volume, float pitch, float pan)
{
    if (voice >= 0) mgrt_aud_voice_set((uint32_t)voice, volume, pitch, pan);
}

int32_t mgrt_voice_active(int32_t voice)
{
    return voice >= 0 && mgrt_aud_voice_active((uint32_t)voice) ? 1 : 0;
}

/* --- songs ---------------------------------------------------------------------------------- */

int32_t mgrt_song_load(int32_t asset, int32_t *duration_ms)
{
    MgrtAudioAsset *a;
    int32_t i;

    for (i = 0; i < MGRT_MAX_SONGS && g_songs[i] != NULL; i++) {}
    if (i == MGRT_MAX_SONGS) {
        mgrt_plat_log("mgrt: more than 32 songs loaded\n");
        return -1;
    }
    a = read_audio(asset, MGRT_ASSET_SONG);
    if (a == NULL) return -1;
    *duration_ms = (int32_t)a->duration_ms;
    g_songs[i] = a;
    return i;
}

void mgrt_song_unload(int32_t song)
{
    if (song < 0 || song >= MGRT_MAX_SONGS || g_songs[song] == NULL) return;
    if (g_song_playing == song) {
        mgrt_aud_song_stop();
        g_song_playing = -1;
    }
    free(g_songs[song]);
    g_songs[song] = NULL;
}

int32_t mgrt_song_play(int32_t song, int32_t repeat)
{
    if (song < 0 || song >= MGRT_MAX_SONGS || g_songs[song] == NULL) return 0;
    if (g_song_playing >= 0) mgrt_aud_song_stop();
    g_song_playing = -1;
    if (!mgrt_aud_song_play((const MgrtAudioAsset *)g_songs[song], repeat != 0)) return 0;
    g_song_playing = song;
    return 1;
}

void mgrt_song_stop(void)
{
    if (g_song_playing >= 0) mgrt_aud_song_stop();
    g_song_playing = -1;
}

void mgrt_song_pause(int32_t paused)
{
    if (g_song_playing >= 0) mgrt_aud_song_pause(paused != 0);
}

void mgrt_song_volume(float volume)
{
    mgrt_aud_song_volume(volume);
}

void mgrt_song_repeat(int32_t repeat)
{
    mgrt_aud_song_repeat(repeat != 0);
}

int32_t mgrt_song_active(void)
{
    return g_song_playing >= 0 && mgrt_aud_song_active() ? 1 : 0;
}

int32_t mgrt_song_position_ms(void)
{
    return g_song_playing >= 0 ? (int32_t)mgrt_aud_song_position_ms() : 0;
}

/* --- sounds from PCM (new SoundEffect(byte[] buffer, ...)) --------------------------------- */

#include <il2c.h>

/* `count` bytes of 16-bit PCM (channels interleaved) from `offset` of `buffer`, converted to
 * the platform's sound format. loop_start/loop_length in frames (0, 0: the whole sound).
 * Returns the sound handle, -1 on bad arguments, -2 without sound hardware. */
int32_t mgrt_sound_create(System_Array *buffer, int32_t offset, int32_t count, int32_t sample_rate,
                          int32_t channels, int32_t loop_start, int32_t loop_length, int32_t *duration_ms)
{
    const uint32_t frames = (uint32_t)count / (2u * (uint32_t)channels);
    const uint8_t  format = mgrt_aud_sound_format();
    MgrtAudioAsset *a;
    const int16_t  *in;
    int16_t        *out;
    uint32_t        f, c, sound;

    if (buffer == NULL || offset < 0 || count < 0 || (intptr_t)offset + count > buffer->Length ||
        channels < 1 || channels > 2 || sample_rate <= 0)
        return -1;
    a = (MgrtAudioAsset *)malloc(sizeof(MgrtAudioAsset) + (size_t)frames * 2u * (size_t)channels);
    if (a == NULL) return -1;
    memset(a, 0, sizeof(*a));
    a->sample_rate = (uint32_t)sample_rate;
    a->channels = (uint16_t)channels;
    a->format = format;
    a->frames = frames;
    a->loop_start = (uint32_t)loop_start;
    a->loop_length = loop_length > 0 ? (uint32_t)loop_length : frames;
    a->duration_ms = (uint32_t)((uint64_t)frames * 1000u / (uint32_t)sample_rate);
    a->data_size = frames * 2u * (uint32_t)channels;
    in = (const int16_t *)((const uint8_t *)il2c_array_item0ptr__(buffer) + offset);
    out = (int16_t *)(a + 1);
    for (f = 0; f < frames; f++)
        for (c = 0; c < (uint32_t)channels; c++) {
            int16_t v;
            memcpy(&v, &in[f * (uint32_t)channels + c], 2);   /* the byte[] may be unaligned */
            if (MGRT_BIG_ENDIAN) v = (int16_t)(((uint16_t)v >> 8) | ((uint16_t)v << 8));   /* little-endian, as on .NET */
            if (format == MGRT_AUDIO_PCM16_PLANAR) out[c * frames + f] = v;
            else out[f * (uint32_t)channels + c] = v;
        }
    *duration_ms = (int32_t)a->duration_ms;
    sound = mgrt_aud_sound_load(a);
    free(a);
    return sound == MGRT_NONE32 ? -2 : (int32_t)sound;
}

/* --- streams (DynamicSoundEffectInstance) --------------------------------------------------- */

#define MGRT_MAX_STREAMS 8
#define MGRT_STREAM_BUFFERS 64

/* Per stream: the end of each submitted buffer (in frames since the stream was opened or
 * stopped), so the buffers still pending are those whose end lies after what was played.
 * Without sound hardware (plat == MGRT_NONE32) the stream plays silently: the frames played
 * follow the clock while it plays, so the buffers finish when they would have been heard. */
typedef struct {
    bool     used;
    uint32_t plat;
    int      channels;
    uint32_t rate;
    uint64_t submitted;                     /* frames */
    uint64_t ends[MGRT_STREAM_BUFFERS];
    int      first, count;                  /* ring of pending buffer ends */
    /* silent streams */
    bool     playing, paused;
    uint64_t played;                        /* frames, up to `since` */
    uint64_t since;                         /* us */
} MgrtStream;

static MgrtStream g_streams[MGRT_MAX_STREAMS];

static MgrtStream *stream(int32_t s)
{
    return s >= 0 && s < MGRT_MAX_STREAMS && g_streams[s].used ? &g_streams[s] : NULL;
}

/* A silent stream: advances `played` to now (it never runs ahead of what was submitted). */
static void silent_advance(MgrtStream *st)
{
    const uint64_t now = mgrt_plat_time_us();
    if (st->playing && !st->paused) {
        st->played += (now - st->since) * st->rate / 1000000u;
        if (st->played > st->submitted) st->played = st->submitted;
    }
    st->since = now;
}

static uint64_t played_frames(MgrtStream *st)
{
    if (st->plat == MGRT_NONE32) { silent_advance(st); return st->played; }
    return st->submitted - mgrt_aud_stream_queued(st->plat);
}

/* -1: no free stream. */
int32_t mgrt_stream_open(int32_t sample_rate, int32_t channels)
{
    int32_t i;
    for (i = 0; i < MGRT_MAX_STREAMS && g_streams[i].used; i++) {}
    if (i == MGRT_MAX_STREAMS) return -1;
    memset(&g_streams[i], 0, sizeof(g_streams[i]));
    g_streams[i].plat = mgrt_aud_stream_open((uint32_t)sample_rate, channels);
    g_streams[i].used = true;
    g_streams[i].channels = channels;
    g_streams[i].rate = (uint32_t)sample_rate;
    return i;
}

void mgrt_stream_close(int32_t s)
{
    MgrtStream *st = stream(s);
    if (st == NULL) return;
    if (st->plat != MGRT_NONE32) mgrt_aud_stream_close(st->plat);
    st->used = false;
}

/* Forgets the buffers that were played. */
static void consume(MgrtStream *st)
{
    const uint64_t played = played_frames(st);
    while (st->count > 0 && st->ends[st->first] <= played) {
        st->first = (st->first + 1) % MGRT_STREAM_BUFFERS;
        st->count--;
    }
}

/* `count` bytes of 16-bit PCM from `offset` of `buffer`. 0, or -1 when too many are queued. */
int32_t mgrt_stream_submit(int32_t s, System_Array *buffer, int32_t offset, int32_t count)
{
    MgrtStream *st = stream(s);
    uint32_t    frames;
    int16_t    *copy;
    if (st == NULL || buffer == NULL || offset < 0 || count < 0 || (intptr_t)offset + count > buffer->Length) return -1;
    consume(st);
    if (st->count == MGRT_STREAM_BUFFERS) return -1;
    frames = (uint32_t)count / (2u * (uint32_t)st->channels);
    if (st->plat != MGRT_NONE32) {
        copy = (int16_t *)malloc((size_t)count + 2u);
        if (copy == NULL) return -1;
        memcpy(copy, (const uint8_t *)il2c_array_item0ptr__(buffer) + offset, (size_t)count);   /* aligned */
        if (MGRT_BIG_ENDIAN) {   /* the byte[] is little-endian PCM, as on .NET */
            uint32_t k;
            for (k = 0; k < (uint32_t)count / 2u; k++) copy[k] = (int16_t)(((uint16_t)copy[k] >> 8) | ((uint16_t)copy[k] << 8));
        }
        if (!mgrt_aud_stream_submit(st->plat, copy, frames)) { free(copy); return -1; }
        free(copy);
    }
    st->submitted += frames;
    st->ends[(st->first + st->count) % MGRT_STREAM_BUFFERS] = st->submitted;
    st->count++;
    return 0;
}

/* Buffers submitted and not yet played (DynamicSoundEffectInstance.PendingBufferCount). */
int32_t mgrt_stream_pending(int32_t s)
{
    MgrtStream *st = stream(s);
    if (st == NULL) return 0;
    consume(st);
    return st->count;
}

void mgrt_stream_play(int32_t s)
{
    MgrtStream *st = stream(s);
    if (st == NULL) return;
    if (st->plat != MGRT_NONE32) { mgrt_aud_stream_play(st->plat); return; }
    silent_advance(st);
    st->playing = true;
    st->paused = false;
}

void mgrt_stream_pause(int32_t s, int32_t paused)
{
    MgrtStream *st = stream(s);
    if (st == NULL) return;
    if (st->plat != MGRT_NONE32) { mgrt_aud_stream_pause(st->plat, paused != 0); return; }
    silent_advance(st);
    st->paused = paused != 0;
}

void mgrt_stream_stop(int32_t s)
{
    MgrtStream *st = stream(s);
    if (st == NULL) return;
    if (st->plat != MGRT_NONE32) mgrt_aud_stream_stop(st->plat);
    st->submitted = st->played = 0;
    st->playing = st->paused = false;
    st->first = st->count = 0;
}

void mgrt_stream_set(int32_t s, float volume, float pitch, float pan)
{
    MgrtStream *st = stream(s);
    if (st != NULL && st->plat != MGRT_NONE32) mgrt_aud_stream_set(st->plat, volume, pitch, pan);
}
