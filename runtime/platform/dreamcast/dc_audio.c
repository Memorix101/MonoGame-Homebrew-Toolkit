/* Dreamcast audio on the AICA through KallistiOS.
 *
 * Sound effects: KOS' sound effect manager (snd_sfx_*), 16-bit PCM in sound RAM, the
 * channels one after the other (the Dreamcast baker stores them so). Each play takes a free
 * AICA channel; pitch is the playback rate (2^pitch), pan is for mono sounds. The AICA
 * channel cannot be changed or paused through the sound effect manager, so:
 *   - volume/pitch/pan changes of a playing SoundEffectInstance take effect at its next Play;
 *   - Pause stops the voice, Resume starts it again from the beginning.
 * Whether a voice still plays is known from its length and rate.
 *
 * Songs: one snd_stream of the AICA's 4-bit ADPCM, fed from the song asset in main RAM.
 * The position is kept by time (the stream buffers a few seconds ahead). */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <kos.h>
#include <dc/sound/sound.h>
#include <dc/sound/sfxmgr.h>
#include <dc/sound/stream.h>

#include "../../core/mgrt_platform.h"
#include "dc_gfx.h"

#define MAX_SOUNDS 128
#define MAX_VOICES 32

typedef struct {
    bool     used;
    sfxhnd_t sfx;
    uint32_t rate, frames;
    uint16_t channels;
} DcSound;

typedef struct {
    bool     active, paused, loop;
    uint8_t  generation;
    int      chn;            /* AICA channel (the left one for stereo sounds) */
    uint32_t sound;
    uint64_t end_us;         /* when a non-looping sound has played out */
    float    volume, pitch, pan;
} DcVoice;

static bool    g_audio;
static DcSound g_sounds[MAX_SOUNDS];
static DcVoice g_voices[MAX_VOICES];

/* song */
static snd_stream_hnd_t   g_stream = SND_STREAM_INVALID;
static const MgrtAudioAsset *g_song;
static const uint8_t      *g_song_data;
static uint32_t g_song_pos;            /* next byte the stream gets */
static bool     g_song_on, g_song_paused, g_song_repeat, g_song_started;
static uint64_t g_song_start_us;       /* time the song would have started if never paused */
static uint64_t g_song_pause_us;
static float    g_song_volume = 1.0f;

void dc_audio_init(void)
{
    if (snd_stream_init() < 0) {
        printf("mgrt: snd_stream_init failed, sound is off\n");
        return;
    }
    g_audio = true;
}

void dc_audio_shutdown(void)
{
    if (!g_audio) return;
    mgrt_aud_song_stop();
    if (g_stream != SND_STREAM_INVALID) snd_stream_destroy(g_stream);
    g_stream = SND_STREAM_INVALID;
    snd_sfx_stop_all();
    snd_sfx_unload_all();
    snd_stream_shutdown();
    g_audio = false;
}

static uint64_t now_us(void)
{
    return timer_us_gettime64();
}

static int clamp255(float v)
{
    int i = (int)(v * 255.0f + 0.5f);
    return i < 0 ? 0 : (i > 255 ? 255 : i);
}

/* --- sound effects ----------------------------------------------------------------------- */

uint32_t mgrt_aud_sound_load(const MgrtAudioAsset *a)
{
    uint32_t i;

    if (!g_audio || a->format != MGRT_AUDIO_PCM16_PLANAR) return MGRT_NONE32;
    for (i = 0; i < MAX_SOUNDS && g_sounds[i].used; i++) {}
    if (i == MAX_SOUNDS) return MGRT_NONE32;
    g_sounds[i].sfx = snd_sfx_load_raw_buf((char *)(a + 1), a->data_size, a->sample_rate, 16, a->channels);
    if (g_sounds[i].sfx == SFXHND_INVALID) {
        printf("mgrt: no sound RAM for a sound of %u bytes\n", (unsigned)a->data_size);
        return MGRT_NONE32;
    }
    g_sounds[i].used = true;
    g_sounds[i].rate = a->sample_rate;
    g_sounds[i].frames = a->frames;
    g_sounds[i].channels = a->channels;
    return i;
}

static bool voice_playing(const DcVoice *v)
{
    return v->active && !v->paused && (v->loop || now_us() < v->end_us);
}

static void stop_channels(DcVoice *v)
{
    if (v->chn < 0) return;
    snd_sfx_stop(v->chn);
    if (g_sounds[v->sound].channels > 1) snd_sfx_stop(v->chn + 1);
    v->chn = -1;
}

void mgrt_aud_sound_unload(uint32_t sound)
{
    int i;

    if (!g_audio || sound >= MAX_SOUNDS || !g_sounds[sound].used) return;
    for (i = 0; i < MAX_VOICES; i++) {
        DcVoice *v = &g_voices[i];
        if (v->active && v->sound == sound) {
            if (voice_playing(v)) stop_channels(v);
            v->active = false;
        }
    }
    snd_sfx_unload(g_sounds[sound].sfx);
    g_sounds[sound].used = false;
}

/* Starts the voice's sound on a free AICA channel. */
static bool start(DcVoice *v)
{
    const DcSound   *s = &g_sounds[v->sound];
    sfx_play_data_t  d;
    float            freq = (float)s->rate * powf(2.0f, v->pitch);
    int              i;

    if (freq > 88200.0f) freq = 88200.0f;
    memset(&d, 0, sizeof(d));
    d.chn = -1;
    d.idx = s->sfx;
    d.vol = clamp255(v->volume);
    d.pan = s->channels > 1 ? 128 : clamp255((v->pan + 1.0f) * 0.5f);
    d.loop = v->loop ? 1 : 0;
    d.freq = (int)freq;
    v->chn = snd_sfx_play_ex(&d);
    if (v->chn < 0) return false;
    v->end_us = now_us() + (uint64_t)((double)s->frames * 1000000.0 / freq);
    /* A channel KOS hands out again belongs to the new voice only. */
    for (i = 0; i < MAX_VOICES; i++) {
        DcVoice *o = &g_voices[i];
        if (o != v && o->active && o->chn >= 0 &&
            (o->chn == v->chn || (s->channels > 1 && o->chn == v->chn + 1) ||
             (g_sounds[o->sound].channels > 1 && o->chn + 1 == v->chn))) {
            o->chn = -1;
            o->end_us = 0;
            o->loop = false;
            o->paused = false;
        }
    }
    return true;
}

static DcVoice *voice(uint32_t handle)
{
    DcVoice *v;

    if (!g_audio || (handle & 0xFFu) >= MAX_VOICES) return NULL;
    v = &g_voices[handle & 0xFFu];
    return v->active && v->generation == (uint8_t)(handle >> 8) ? v : NULL;
}

uint32_t mgrt_aud_play(uint32_t sound, float volume, float pitch, float pan, bool loop)
{
    DcVoice *v = NULL;
    int      i;

    if (!g_audio || sound >= MAX_SOUNDS || !g_sounds[sound].used) return MGRT_NONE32;
    for (i = 0; i < MAX_VOICES; i++) {
        if (!voice_playing(&g_voices[i]) && !g_voices[i].paused) {
            v = &g_voices[i];
            break;
        }
    }
    if (v == NULL) return MGRT_NONE32;
    v->active = true;
    v->paused = false;
    v->loop = loop;
    v->sound = sound;
    v->volume = volume;
    v->pitch = pitch;
    v->pan = pan;
    v->generation++;
    if (!start(v)) {
        v->active = false;
        return MGRT_NONE32;
    }
    return (uint32_t)i | ((uint32_t)v->generation << 8);
}

void mgrt_aud_voice_stop(uint32_t handle)
{
    DcVoice *v = voice(handle);

    if (v == NULL) return;
    if (voice_playing(v)) stop_channels(v);
    v->active = false;
    v->paused = false;
}

void mgrt_aud_voice_pause(uint32_t handle, bool paused)
{
    DcVoice *v = voice(handle);

    if (v == NULL || v->paused == paused) return;
    if (paused) {
        if (!voice_playing(v)) return;
        stop_channels(v);
        v->paused = true;
    } else {
        v->paused = false;
        if (!start(v)) v->active = false;
    }
}

void mgrt_aud_voice_set(uint32_t handle, float volume, float pitch, float pan)
{
    DcVoice *v = voice(handle);

    if (v == NULL) return;
    v->volume = volume;
    v->pitch = pitch;
    v->pan = pan;
}

bool mgrt_aud_voice_active(uint32_t handle)
{
    DcVoice *v = voice(handle);
    return v != NULL && (v->paused || voice_playing(v));
}

/* --- songs ---------------------------------------------------------------------------------- */

static uint64_t song_played_us(void)
{
    if (!g_song_on) return 0;
    return (g_song_paused ? g_song_pause_us : now_us()) - g_song_start_us;
}

static uint32_t song_bytes_per_second(void)
{
    return g_song->sample_rate * g_song->channels / 2u;   /* 4 bits per sample */
}

/* Called by snd_stream_poll: `request` is in bytes. */
static void *song_data(snd_stream_hnd_t hnd, int request, int *received)
{
    uint32_t left;

    (void)hnd;
    *received = 0;
    if (!g_song_on || g_song_paused) return NULL;
    left = g_song->data_size - g_song_pos;
    if (left == 0) {
        if (!g_song_repeat) return NULL;
        g_song_pos = 0;
        left = g_song->data_size;
    }
    if ((uint32_t)request > left) request = (int)left;
    *received = request;
    g_song_pos += (uint32_t)request;
    return (void *)(g_song_data + g_song_pos - (uint32_t)request);
}

static void start_stream(void)
{
    if (g_stream == SND_STREAM_INVALID) {
        g_stream = snd_stream_alloc(song_data, SND_STREAM_BUFFER_MAX_ADPCM);
        if (g_stream == SND_STREAM_INVALID) return;
    }
    snd_stream_volume(g_stream, clamp255(g_song_volume));
    snd_stream_start_adpcm(g_stream, g_song->sample_rate, g_song->channels > 1 ? 1 : 0);
    g_song_started = true;
}

bool mgrt_aud_song_play(const MgrtAudioAsset *a, bool repeat)
{
    if (!g_audio || a->format != MGRT_AUDIO_AICA_ADPCM) return false;
    mgrt_aud_song_stop();
    g_song = a;
    g_song_data = (const uint8_t *)(a + 1);
    g_song_pos = 0;
    g_song_repeat = repeat;
    g_song_on = true;
    g_song_paused = false;
    g_song_start_us = now_us();
    start_stream();
    return g_song_started;
}

void mgrt_aud_song_stop(void)
{
    if (g_song_started) snd_stream_stop(g_stream);
    g_song_started = false;
    g_song_on = false;
    g_song = NULL;
}

void mgrt_aud_song_pause(bool paused)
{
    if (!g_song_on || g_song_paused == paused) return;
    if (paused) {
        g_song_pause_us = now_us();
        if (g_song_started) snd_stream_stop(g_stream);
        g_song_started = false;
        g_song_paused = true;
    } else {
        /* Continue where the listener was, not where the stream had buffered up to. */
        const uint64_t played = g_song_pause_us - g_song_start_us;
        uint32_t pos = (uint32_t)(played * song_bytes_per_second() / 1000000u);
        if (g_song_repeat) pos %= g_song->data_size;
        if (pos > g_song->data_size) pos = g_song->data_size;
        g_song_pos = pos & ~31u;
        g_song_start_us = now_us() - played;
        g_song_paused = false;
        start_stream();
    }
}

void mgrt_aud_song_volume(float volume)
{
    g_song_volume = volume;
    if (g_song_started) snd_stream_volume(g_stream, clamp255(volume));
}

void mgrt_aud_song_repeat(bool repeat)
{
    g_song_repeat = repeat;
}

bool mgrt_aud_song_active(void)
{
    if (!g_song_on) return false;
    return g_song_repeat || song_played_us() / 1000u < g_song->duration_ms;
}

uint32_t mgrt_aud_song_position_ms(void)
{
    uint64_t ms;

    if (!g_song_on) return 0;
    ms = song_played_us() / 1000u;
    if (g_song_repeat && g_song->duration_ms > 0) ms %= g_song->duration_ms;
    return (uint32_t)ms;
}

static void dc_streams_update(void);

void mgrt_aud_update(void)
{
    if (!g_audio) return;
    dc_streams_update();
    if (g_song_started) {
        snd_stream_poll(g_stream);
        /* Played out without repeat: stop the stream before it plays its buffer again. */
        if (!g_song_repeat && song_played_us() / 1000u >= g_song->duration_ms) {
            snd_stream_stop(g_stream);
            g_song_started = false;
        }
    }
}

/* --- sounds made by the game, streams (DynamicSoundEffectInstance) ------------------------- */

uint8_t mgrt_aud_sound_format(void) { return MGRT_AUDIO_PCM16_PLANAR; }

/* A KallistiOS snd_stream of 16-bit PCM per stream (the song takes one of the four), its
 * callback filled from our queue in main RAM, with silence when it runs dry. Pitch is the
 * playback rate, applied when the stream starts (Play, Resume); pause stops the stream. */
#define MAX_STREAMS   3
#define STREAM_BYTES  8192   /* per channel in sound RAM */

typedef struct {
    bool             used, playing, paused;
    snd_stream_hnd_t hnd;
    uint32_t         rate;
    int              channels;
    int16_t         *queue;
    uint32_t         head, length, capacity;   /* frames */
    float            volume, pitch, pan;
    int16_t          work[STREAM_BYTES];        /* what the callback hands over */
} DcStream;

static DcStream g_dstreams[MAX_STREAMS];

static DcStream *dc_stream(uint32_t s)
{
    return g_audio && s < MAX_STREAMS && g_dstreams[s].used ? &g_dstreams[s] : NULL;
}

static void *stream_data(snd_stream_hnd_t hnd, int request, int *received)
{
    DcStream *st = NULL;
    uint32_t  frames, n, i;
    for (i = 0; i < MAX_STREAMS; i++)
        if (g_dstreams[i].used && g_dstreams[i].hnd == hnd) st = &g_dstreams[i];
    if (st == NULL) { *received = 0; return NULL; }
    if (request > (int)sizeof(st->work)) request = (int)sizeof(st->work);
    frames = (uint32_t)request / (2u * (uint32_t)st->channels);
    n = st->length - st->head;
    if (n > frames) n = frames;
    memset(st->work, 0, (size_t)frames * 2u * (size_t)st->channels);
    memcpy(st->work, st->queue + (size_t)st->head * (size_t)st->channels, (size_t)n * 2u * (size_t)st->channels);
    st->head += n;
    if (st->head == st->length) st->head = st->length = 0;
    *received = (int)(frames * 2u * (uint32_t)st->channels);
    return st->work;
}

static void stream_start(DcStream *st)
{
    const float rate = (float)st->rate * powf(2.0f, st->pitch);
    snd_stream_start(st->hnd, (uint32_t)(rate + 0.5f), st->channels > 1 ? 1 : 0);
    snd_stream_volume(st->hnd, clamp255(st->volume));
    {
        const int p = clamp255((st->pan + 1.0f) * 0.5f);
        if (st->channels > 1) snd_stream_pan(st->hnd, 0, 255);
        else snd_stream_pan(st->hnd, p, p);
    }
}

uint32_t mgrt_aud_stream_open(uint32_t sample_rate, int channels)
{
    uint32_t i;
    if (!g_audio) return MGRT_NONE32;
    for (i = 0; i < MAX_STREAMS && g_dstreams[i].used; i++) {}
    if (i == MAX_STREAMS) return MGRT_NONE32;
    memset(&g_dstreams[i], 0, sizeof(g_dstreams[i]));
    g_dstreams[i].hnd = snd_stream_alloc(stream_data, STREAM_BYTES);
    if (g_dstreams[i].hnd == SND_STREAM_INVALID) return MGRT_NONE32;
    g_dstreams[i].used = true;
    g_dstreams[i].rate = sample_rate;
    g_dstreams[i].channels = channels;
    g_dstreams[i].volume = 1.0f;
    return i;
}

void mgrt_aud_stream_close(uint32_t s)
{
    DcStream *st = dc_stream(s);
    if (st == NULL) return;
    if (st->playing && !st->paused) snd_stream_stop(st->hnd);
    snd_stream_destroy(st->hnd);
    free(st->queue);
    st->used = false;
}

bool mgrt_aud_stream_submit(uint32_t s, const int16_t *frames, uint32_t count)
{
    DcStream *st = dc_stream(s);
    if (st == NULL) return false;
    if (st->head > 0) {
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
        if (grown == NULL) return false;
        st->queue = grown;
        st->capacity = cap;
    }
    memcpy(st->queue + (size_t)st->length * (size_t)st->channels, frames, (size_t)count * 2u * (size_t)st->channels);
    st->length += count;
    return true;
}

uint32_t mgrt_aud_stream_queued(uint32_t s)
{
    DcStream *st = dc_stream(s);
    return st != NULL ? st->length - st->head : 0u;
}

void mgrt_aud_stream_play(uint32_t s)
{
    DcStream *st = dc_stream(s);
    if (st == NULL || st->playing) return;
    st->playing = true;
    st->paused = false;
    stream_start(st);
}

void mgrt_aud_stream_pause(uint32_t s, bool paused)
{
    DcStream *st = dc_stream(s);
    if (st == NULL || !st->playing || st->paused == paused) return;
    if (paused) snd_stream_stop(st->hnd);
    else stream_start(st);
    st->paused = paused;
}

void mgrt_aud_stream_stop(uint32_t s)
{
    DcStream *st = dc_stream(s);
    if (st == NULL) return;
    if (st->playing && !st->paused) snd_stream_stop(st->hnd);
    st->playing = st->paused = false;
    st->head = st->length = 0;
}

void mgrt_aud_stream_set(uint32_t s, float volume, float pitch, float pan)
{
    DcStream *st = dc_stream(s);
    if (st == NULL) return;
    st->volume = volume;
    st->pitch = pitch;   /* at the next start */
    st->pan = pan;
    if (st->playing && !st->paused) {
        const int p = clamp255((pan + 1.0f) * 0.5f);
        snd_stream_volume(st->hnd, clamp255(volume));
        if (st->channels == 1) snd_stream_pan(st->hnd, p, p);
    }
}

static void dc_streams_update(void)
{
    int i;
    for (i = 0; i < MAX_STREAMS; i++)
        if (g_dstreams[i].used && g_dstreams[i].playing && !g_dstreams[i].paused) snd_stream_poll(g_dstreams[i].hnd);
}
