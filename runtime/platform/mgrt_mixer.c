/* The sound mixer of the platforms whose hardware plays blocks of samples a program hands it
 * (PSP, Wii, Xbox; runtime/platform/mgrt_mixer.h): the mgrt_aud_* functions of mgrt_platform.h on
 * top of one mix function, which the platform's audio thread calls for each block.
 *
 * Sound effects are interleaved 16-bit PCM in the package (the baker's format, in the CPU's
 * byte order). Pitch changes the step through the samples (linear interpolation); pan is a
 * linear balance. A song plays from its asset in memory: PCM as it is, Ogg Vorbis decoded by
 * stb_vorbis (mgrt_vorbis.c) a block at a time while it plays. Streams
 * (DynamicSoundEffectInstance) are queues of frames the core submits. */
#include <math.h>
#include <stdlib.h>
#include <string.h>

#include "../core/mgrt_core.h"
#include "../core/mgrt_platform.h"
#include "mgrt_mixer.h"

#define STB_VORBIS_HEADER_ONLY
#define STB_VORBIS_NO_PUSHDATA_API
#define STB_VORBIS_NO_STDIO
#include "stb_vorbis.c"

#define MIX_FRAMES  MGRT_MIXER_FRAMES
#define MAX_SOUNDS  128
#define MAX_VOICES  32
#define MAX_STREAMS 4

typedef struct {
    int16_t *samples;    /* NULL: free */
    uint32_t frames, rate, loop_start, loop_length;
    uint8_t  channels;
} Sound;

typedef struct {
    bool     active, paused, loop;
    uint8_t  generation;
    uint32_t sound;
    uint64_t pos;        /* frames, 32.32 fixed point */
    uint64_t step;
    int32_t  gain_l, gain_r;   /* 0..65536 */
} Voice;

typedef struct {
    bool     used, playing, paused;
    int      channels;
    uint32_t rate;
    int16_t *queue;      /* interleaved */
    uint32_t head, length, capacity;   /* frames */
    uint64_t pos, step;  /* within the head frame, 32.32 */
    int32_t  gain_l, gain_r;
} Stream;

static Sound   g_sounds[MAX_SOUNDS];
static Voice   g_voices[MAX_VOICES];
static Stream  g_streams[MAX_STREAMS];
static bool    g_audio;
static uint32_t g_mix_rate = 44100;
static void   (*g_lock)(void);
static void   (*g_unlock)(void);

/* the song: one at a time, from its asset */
static const MgrtAudioAsset *g_song;
static bool     g_song_paused, g_song_repeat, g_song_ended;
static uint64_t g_song_pos, g_song_step;
static int32_t  g_song_gain = 65536;

/* a Vorbis song: the decoded block (its first frame is the last of the block before, so the
 * interpolation goes on across blocks), and the frames before it in the song */
#define SONG_FRAMES 1024   /* decoded at a time: about a packet, so the cost is spread evenly */
static stb_vorbis *g_vorbis;
static int         g_vorbis_channels;
static uint32_t    g_vorbis_rate, g_vorbis_total;
static int16_t     g_vorbis_block[(SONG_FRAMES + 1) * 2];
static uint32_t    g_vorbis_len, g_vorbis_base;

/* Makes sure the frame at g_song_pos and the one after it are decoded; false at the end of a
 * song that does not repeat (after its last frame). */
static bool vorbis_ahead(void)
{
    const int ch = g_vorbis_channels;
    int       n;
    if ((uint32_t)(g_song_pos >> 32) + 1 < g_vorbis_len) return true;
    if (g_vorbis_len > 0) {   /* keep the last frame as the first */
        memmove(g_vorbis_block, g_vorbis_block + (size_t)(g_vorbis_len - 1) * (size_t)ch, (size_t)ch * 2u);
        g_song_pos -= (uint64_t)(g_vorbis_len - 1) << 32;
        g_vorbis_base += g_vorbis_len - 1;
        g_vorbis_len = 1;
    }
    {
        const uint64_t t0 = g_mgrt_profile ? mgrt_plat_time_us() : 0;
        n = stb_vorbis_get_samples_short_interleaved(g_vorbis, ch, g_vorbis_block + (size_t)g_vorbis_len * (size_t)ch,
                                                     SONG_FRAMES * ch);
        if (g_mgrt_profile) mgrt_profile_add(MGRT_PROF_X1, mgrt_plat_time_us() - t0);   /* x1: decoding */
    }
    if (n <= 0 && g_song_repeat) {
        stb_vorbis_seek_start(g_vorbis);
        g_vorbis_base = g_vorbis_total > 0 ? g_vorbis_base % g_vorbis_total : 0;
        n = stb_vorbis_get_samples_short_interleaved(g_vorbis, ch, g_vorbis_block + (size_t)g_vorbis_len * (size_t)ch,
                                                     SONG_FRAMES * ch);
    }
    if (n > 0) g_vorbis_len += (uint32_t)n;
    return (uint32_t)(g_song_pos >> 32) < g_vorbis_len;
}

static void vorbis_close(void)
{
    if (g_vorbis != NULL) stb_vorbis_close(g_vorbis);
    g_vorbis = NULL;
}

static void lock(void) { if (g_lock != NULL) g_lock(); }
static void unlock(void) { if (g_unlock != NULL) g_unlock(); }

/* rate * 2^pitch / the mixing rate, 32.32. libm's exp2f: sh4zam's shz_pow2f is off by up to 5.7%
 * (its documentation), almost a semitone. */
static uint64_t step_of(uint32_t rate, float pitch)
{
    const float k = (float)rate / (float)g_mix_rate * exp2f(pitch);
    return (uint64_t)(k * 4294967296.0f);
}

static void gains(float volume, float pan, int32_t *l, int32_t *r)
{
    float lf = volume * (pan > 0.0f ? 1.0f - pan : 1.0f), rf = volume * (pan < 0.0f ? 1.0f + pan : 1.0f);
    *l = (int32_t)(lf * 65536.0f);
    *r = (int32_t)(rf * 65536.0f);
}

/* the sample pair at a 32.32 position of interleaved PCM, interpolated */
static void sample_at(const int16_t *s, uint8_t channels, uint32_t frames, uint64_t pos, int32_t *l, int32_t *r)
{
    uint32_t i = (uint32_t)(pos >> 32), j = i + 1 < frames ? i + 1 : i;
    int32_t  f = (int32_t)((pos >> 16) & 0xFFFF);
    if (channels == 2) {
        *l = s[i * 2] + (((s[j * 2] - s[i * 2]) * f) >> 16);
        *r = s[i * 2 + 1] + (((s[j * 2 + 1] - s[i * 2 + 1]) * f) >> 16);
    } else {
        *l = *r = s[i] + (((s[j] - s[i]) * f) >> 16);
    }
}

static void mix(int32_t *out)
{
    int v, k;
    memset(out, 0, sizeof(int32_t) * MIX_FRAMES * 2);
    for (v = 0; v < MAX_VOICES; v++) {
        Voice       *voice = &g_voices[v];
        const Sound *s;
        if (!voice->active || voice->paused) continue;
        s = &g_sounds[voice->sound];
        if (s->samples == NULL) { voice->active = false; continue; }
        for (k = 0; k < MIX_FRAMES; k++) {
            int32_t l, r;
            uint32_t frame = (uint32_t)(voice->pos >> 32);
            uint32_t end = voice->loop ? s->loop_start + s->loop_length : s->frames;
            if (end > s->frames || end == 0) end = s->frames;
            if (frame >= end) {
                if (!voice->loop) { voice->active = false; break; }
                voice->pos -= (uint64_t)(end - s->loop_start) << 32;
                frame = (uint32_t)(voice->pos >> 32);
            }
            sample_at(s->samples, s->channels, s->frames, voice->pos, &l, &r);
            out[k * 2] += (l * voice->gain_l) >> 16;
            out[k * 2 + 1] += (r * voice->gain_r) >> 16;
            voice->pos += voice->step;
        }
    }
    if (g_vorbis != NULL && !g_song_paused && !g_song_ended) {
        for (k = 0; k < MIX_FRAMES; k++) {
            int32_t l, r;
            if (!vorbis_ahead()) { g_song_ended = true; break; }
            sample_at(g_vorbis_block, (uint8_t)g_vorbis_channels, g_vorbis_len, g_song_pos, &l, &r);
            out[k * 2] += (l * g_song_gain) >> 16;
            out[k * 2 + 1] += (r * g_song_gain) >> 16;
            g_song_pos += g_song_step;
        }
    } else if (g_song != NULL && !g_song_paused && !g_song_ended) {
        const int16_t *s = (const int16_t *)(g_song + 1);
        for (k = 0; k < MIX_FRAMES; k++) {
            int32_t l, r;
            if ((uint32_t)(g_song_pos >> 32) >= g_song->frames) {
                if (!g_song_repeat) { g_song_ended = true; break; }
                g_song_pos = 0;
            }
            sample_at(s, (uint8_t)g_song->channels, g_song->frames, g_song_pos, &l, &r);
            out[k * 2] += (l * g_song_gain) >> 16;
            out[k * 2 + 1] += (r * g_song_gain) >> 16;
            g_song_pos += g_song_step;
        }
    }
    for (v = 0; v < MAX_STREAMS; v++) {
        Stream *st = &g_streams[v];
        if (!st->used || !st->playing || st->paused) continue;
        for (k = 0; k < MIX_FRAMES && st->head < st->length; k++) {
            int32_t l, r;
            sample_at(st->queue + (size_t)st->head * (size_t)st->channels, (uint8_t)st->channels, st->length - st->head,
                      st->pos, &l, &r);
            out[k * 2] += (l * st->gain_l) >> 16;
            out[k * 2 + 1] += (r * st->gain_r) >> 16;
            st->pos += st->step;
            st->head += (uint32_t)(st->pos >> 32);
            st->pos &= 0xFFFFFFFFull;
        }
    }
}

void mgrt_mixer_start(uint32_t rate, void (*lock_fn)(void), void (*unlock_fn)(void))
{
    g_mix_rate = rate;
    g_lock = lock_fn;
    g_unlock = unlock_fn;
    g_audio = true;
}

void mgrt_mixer_stop(void)
{
    g_audio = false;
}

void mgrt_mixer_mix(int16_t *block)
{
    static int32_t mixed[MIX_FRAMES * 2];
    int            k;
    lock();
    mix(mixed);
    unlock();
    for (k = 0; k < MIX_FRAMES * 2; k++) {
        const int32_t x = mixed[k];
        block[k] = (int16_t)(x > 32767 ? 32767 : (x < -32768 ? -32768 : x));
    }
}

uint8_t mgrt_aud_sound_format(void) { return MGRT_AUDIO_PCM16; }

/* --- sound effects ------------------------------------------------------------------------ */

uint32_t mgrt_aud_sound_load(const MgrtAudioAsset *a)
{
    uint32_t i;
    if (!g_audio || a->format != MGRT_AUDIO_PCM16 || a->channels < 1 || a->channels > 2) return MGRT_NONE32;
    for (i = 0; i < MAX_SOUNDS && g_sounds[i].samples != NULL; i++) {}
    if (i == MAX_SOUNDS) return MGRT_NONE32;
    g_sounds[i].samples = (int16_t *)malloc(a->data_size);
    if (g_sounds[i].samples == NULL) return MGRT_NONE32;
    memcpy(g_sounds[i].samples, a + 1, a->data_size);
    g_sounds[i].frames = a->frames;
    g_sounds[i].rate = a->sample_rate;
    g_sounds[i].channels = (uint8_t)a->channels;
    g_sounds[i].loop_start = a->loop_start;
    g_sounds[i].loop_length = a->loop_length;
    return i;
}

void mgrt_aud_sound_unload(uint32_t sound)
{
    int v;
    if (sound >= MAX_SOUNDS || g_sounds[sound].samples == NULL) return;
    lock();
    for (v = 0; v < MAX_VOICES; v++)
        if (g_voices[v].active && g_voices[v].sound == sound) g_voices[v].active = false;
    free(g_sounds[sound].samples);
    g_sounds[sound].samples = NULL;
    unlock();
}

static Voice *voice_of(uint32_t handle)
{
    uint32_t i = handle & 0xFFu;
    if (handle == MGRT_NONE32 || i >= MAX_VOICES) return NULL;
    if (g_voices[i].generation != (uint8_t)(handle >> 8)) return NULL;
    return &g_voices[i];
}

uint32_t mgrt_aud_play(uint32_t sound, float volume, float pitch, float pan, bool loop)
{
    uint32_t i, handle;
    if (sound >= MAX_SOUNDS || g_sounds[sound].samples == NULL) return MGRT_NONE32;
    lock();
    for (i = 0; i < MAX_VOICES && g_voices[i].active; i++) {}
    if (i == MAX_VOICES) { unlock(); return MGRT_NONE32; }
    g_voices[i].generation++;
    g_voices[i].active = true;
    g_voices[i].paused = false;
    g_voices[i].loop = loop;
    g_voices[i].sound = sound;
    g_voices[i].pos = 0;
    g_voices[i].step = step_of(g_sounds[sound].rate, pitch);
    gains(volume, pan, &g_voices[i].gain_l, &g_voices[i].gain_r);
    handle = i | ((uint32_t)g_voices[i].generation << 8);
    unlock();
    return handle;
}

void mgrt_aud_voice_stop(uint32_t voice)
{
    Voice *v = voice_of(voice);
    if (v != NULL) v->active = false;
}

void mgrt_aud_voice_pause(uint32_t voice, bool paused)
{
    Voice *v = voice_of(voice);
    if (v != NULL) v->paused = paused;
}

void mgrt_aud_voice_set(uint32_t voice, float volume, float pitch, float pan)
{
    Voice *v = voice_of(voice);
    if (v == NULL) return;
    lock();
    v->step = step_of(g_sounds[v->sound].rate, pitch);
    gains(volume, pan, &v->gain_l, &v->gain_r);
    unlock();
}

bool mgrt_aud_voice_active(uint32_t voice)
{
    Voice *v = voice_of(voice);
    return v != NULL && v->active;
}

/* --- songs ------------------------------------------------------------------------------------- */

bool mgrt_aud_song_play(const MgrtAudioAsset *song, bool repeat)
{
    stb_vorbis *v = NULL;
    if (!g_audio) return false;
    if (song->format == MGRT_AUDIO_VORBIS) {
        int                err = 0;
        stb_vorbis_info    info;
        v = stb_vorbis_open_memory((const unsigned char *)(song + 1), (int)song->data_size, &err, NULL);
        if (v == NULL) {
            mgrt_plat_log("mgrt: a song's Ogg Vorbis data cannot be read\n");
            return false;
        }
        info = stb_vorbis_get_info(v);
        if (info.channels < 1 || info.channels > 2 || info.sample_rate == 0) {
            stb_vorbis_close(v);
            return false;
        }
    } else if (song->format != MGRT_AUDIO_PCM16 || song->channels < 1 || song->channels > 2) {
        return false;
    }
    lock();
    vorbis_close();
    g_song = song;
    g_song_pos = 0;
    if (v != NULL) {
        const stb_vorbis_info info = stb_vorbis_get_info(v);
        g_vorbis = v;
        g_vorbis_channels = info.channels;
        g_vorbis_rate = info.sample_rate;
        g_vorbis_total = stb_vorbis_stream_length_in_samples(v);
        g_vorbis_len = g_vorbis_base = 0;
        g_song_step = step_of(info.sample_rate, 0.0f);
    } else {
        g_song_step = step_of(song->sample_rate, 0.0f);
    }
    g_song_repeat = repeat;
    g_song_paused = false;
    g_song_ended = false;
    unlock();
    return true;
}

void mgrt_aud_song_stop(void) { lock(); vorbis_close(); g_song = NULL; unlock(); }
void mgrt_aud_song_pause(bool paused) { g_song_paused = paused; }
void mgrt_aud_song_volume(float volume) { g_song_gain = (int32_t)(volume * 65536.0f); }
void mgrt_aud_song_repeat(bool repeat) { g_song_repeat = repeat; }
bool mgrt_aud_song_active(void) { return g_song != NULL && !g_song_ended; }

uint32_t mgrt_aud_song_position_ms(void)
{
    if (g_vorbis != NULL) {
        uint64_t frame = g_vorbis_base + (g_song_pos >> 32);
        if (g_vorbis_total > 0) frame %= g_vorbis_total;
        return (uint32_t)(frame * 1000u / g_vorbis_rate);
    }
    if (g_song == NULL || g_song->sample_rate == 0) return 0;
    return (uint32_t)((g_song_pos >> 32) * 1000u / g_song->sample_rate);
}

void mgrt_aud_update(void) { }

/* --- streams --------------------------------------------------------------------------------- */

static Stream *stream_of(uint32_t s)
{
    return s < MAX_STREAMS && g_streams[s].used ? &g_streams[s] : NULL;
}

uint32_t mgrt_aud_stream_open(uint32_t sample_rate, int channels)
{
    uint32_t i;
    if (!g_audio) return MGRT_NONE32;
    for (i = 0; i < MAX_STREAMS && g_streams[i].used; i++) {}
    if (i == MAX_STREAMS) return MGRT_NONE32;
    memset(&g_streams[i], 0, sizeof(g_streams[i]));
    g_streams[i].used = true;
    g_streams[i].channels = channels;
    g_streams[i].rate = sample_rate;
    g_streams[i].step = step_of(sample_rate, 0.0f);
    g_streams[i].gain_l = g_streams[i].gain_r = 65536;
    return i;
}

void mgrt_aud_stream_close(uint32_t s)
{
    Stream *st = stream_of(s);
    if (st == NULL) return;
    lock();
    free(st->queue);
    st->used = false;
    unlock();
}

bool mgrt_aud_stream_submit(uint32_t s, const int16_t *frames, uint32_t count)
{
    Stream *st = stream_of(s);
    bool    ok = true;
    if (st == NULL) return false;
    lock();
    if (st->head > 0) {   /* compact */
        memmove(st->queue, st->queue + (size_t)st->head * (size_t)st->channels,
                (size_t)(st->length - st->head) * 2u * (size_t)st->channels);
        st->length -= st->head;
        st->head = 0;
    }
    if (st->length + count > st->capacity) {
        uint32_t cap = st->capacity != 0 ? st->capacity : 8192;
        int16_t *grown;
        while (cap < st->length + count) cap *= 2;
        grown = (int16_t *)realloc(st->queue, (size_t)cap * 2u * (size_t)st->channels);
        if (grown == NULL) ok = false;
        else { st->queue = grown; st->capacity = cap; }
    }
    if (ok) {
        memcpy(st->queue + (size_t)st->length * (size_t)st->channels, frames, (size_t)count * 2u * (size_t)st->channels);
        st->length += count;
    }
    unlock();
    return ok;
}

uint32_t mgrt_aud_stream_queued(uint32_t s)
{
    Stream *st = stream_of(s);
    return st != NULL ? st->length - st->head : 0u;
}

void mgrt_aud_stream_play(uint32_t s) { Stream *st = stream_of(s); if (st != NULL) { st->playing = true; st->paused = false; } }
void mgrt_aud_stream_pause(uint32_t s, bool paused) { Stream *st = stream_of(s); if (st != NULL) st->paused = paused; }

void mgrt_aud_stream_stop(uint32_t s)
{
    Stream *st = stream_of(s);
    if (st == NULL) return;
    lock();
    st->playing = st->paused = false;
    st->head = st->length = 0;
    st->pos = 0;
    unlock();
}

void mgrt_aud_stream_set(uint32_t s, float volume, float pitch, float pan)
{
    Stream *st = stream_of(s);
    if (st == NULL) return;
    lock();
    st->step = step_of(st->rate, pitch);
    gains(volume, pan, &st->gain_l, &st->gain_r);
    unlock();
}
