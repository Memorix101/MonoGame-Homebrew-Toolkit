/* PC audio on raylib (miniaudio): sound effects as raylib Sounds, played through a pool of
 * sound aliases (one per voice, so a sound can play several times at once, as XNA's
 * fire-and-forget SoundEffect.Play), songs as raylib music streams of the Ogg Vorbis file
 * the content pipeline stored (what MonoGame plays on DesktopGL).
 *
 * MGRT_NOAUDIO=1 turns audio off (the framework then plays nothing). */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <raylib.h>

#include "../../core/mgrt_platform.h"

#define MAX_SOUNDS 256
#define MAX_VOICES 32   /* MonoGame's OpenAL limit is 256 sources; 32 is plenty for 2D games */

typedef struct {
    bool  used;
    Sound sound;
} PcSound;

typedef struct {
    bool     active;     /* has an alias that belongs to a play */
    bool     paused, loop;
    uint32_t sound;
    uint8_t  generation;
    Sound    alias;
} PcVoice;

static bool    g_audio;
static PcSound g_sounds[MAX_SOUNDS];
static PcVoice g_voices[MAX_VOICES];

static bool  g_song_loaded, g_song_paused, g_song_repeat, g_song_ended;
static Music g_music;
static float g_song_volume = 1.0f;

void pc_audio_init(void)
{
    if (getenv("MGRT_NOAUDIO") != NULL) return;
    InitAudioDevice();
    g_audio = IsAudioDeviceReady();
    if (!g_audio) fprintf(stderr, "mgrt: no audio device, sound is off\n");
}

void pc_audio_shutdown(void)
{
    int i;

    if (!g_audio) return;
    mgrt_aud_song_stop();
    for (i = 0; i < MAX_VOICES; i++) {
        if (g_voices[i].active) UnloadSoundAlias(g_voices[i].alias);
        g_voices[i].active = false;
    }
    for (i = 0; i < MAX_SOUNDS; i++) {
        if (g_sounds[i].used) UnloadSound(g_sounds[i].sound);
        g_sounds[i].used = false;
    }
    CloseAudioDevice();
    g_audio = false;
}

uint32_t mgrt_aud_sound_load(const MgrtAudioAsset *a)
{
    Wave     wave;
    uint32_t i;

    if (!g_audio || a->format != MGRT_AUDIO_PCM16) return MGRT_NONE32;
    for (i = 0; i < MAX_SOUNDS && g_sounds[i].used; i++) {}
    if (i == MAX_SOUNDS) return MGRT_NONE32;
    wave.frameCount = a->frames;
    wave.sampleRate = a->sample_rate;
    wave.sampleSize = 16;
    wave.channels = a->channels;
    wave.data = (void *)(a + 1);
    g_sounds[i].sound = LoadSoundFromWave(wave);   /* copies the samples */
    g_sounds[i].used = true;
    return i;
}

static void release_voice(PcVoice *v)
{
    if (v->active) {
        StopSound(v->alias);
        UnloadSoundAlias(v->alias);
    }
    v->active = false;
    v->paused = false;
}

void mgrt_aud_sound_unload(uint32_t sound)
{
    int i;

    if (!g_audio || sound >= MAX_SOUNDS || !g_sounds[sound].used) return;
    for (i = 0; i < MAX_VOICES; i++) {
        if (g_voices[i].active && g_voices[i].sound == sound) release_voice(&g_voices[i]);
    }
    UnloadSound(g_sounds[sound].sound);
    g_sounds[sound].used = false;
}

static bool voice_busy(const PcVoice *v)
{
    return v->active && (v->paused || v->loop || IsSoundPlaying(v->alias));
}

/* Voice handles: slot in the low byte, generation in the second (stale handles do nothing). */
static PcVoice *voice(uint32_t handle)
{
    PcVoice *v;

    if (!g_audio || (handle & 0xFFu) >= MAX_VOICES) return NULL;
    v = &g_voices[handle & 0xFFu];
    return v->active && v->generation == (uint8_t)(handle >> 8) ? v : NULL;
}

static void apply(PcVoice *v, float volume, float pitch, float pan)
{
    SetSoundVolume(v->alias, volume);
    SetSoundPitch(v->alias, powf(2.0f, pitch));
    SetSoundPan(v->alias, pan);
}

uint32_t mgrt_aud_play(uint32_t sound, float volume, float pitch, float pan, bool loop)
{
    PcVoice *v = NULL;
    int      i;

    if (!g_audio || sound >= MAX_SOUNDS || !g_sounds[sound].used) return MGRT_NONE32;
    for (i = 0; i < MAX_VOICES; i++) {
        if (!voice_busy(&g_voices[i])) {
            v = &g_voices[i];
            break;
        }
    }
    if (v == NULL) return MGRT_NONE32;
    release_voice(v);
    v->alias = LoadSoundAlias(g_sounds[sound].sound);
    v->active = true;
    v->loop = loop;
    v->sound = sound;
    v->generation++;
    apply(v, volume, pitch, pan);
    PlaySound(v->alias);
    return (uint32_t)i | ((uint32_t)v->generation << 8);
}

void mgrt_aud_voice_stop(uint32_t handle)
{
    PcVoice *v = voice(handle);
    if (v != NULL) release_voice(v);
}

void mgrt_aud_voice_pause(uint32_t handle, bool paused)
{
    PcVoice *v = voice(handle);

    if (v == NULL || v->paused == paused) return;
    if (paused) PauseSound(v->alias);
    else ResumeSound(v->alias);
    v->paused = paused;
}

void mgrt_aud_voice_set(uint32_t handle, float volume, float pitch, float pan)
{
    PcVoice *v = voice(handle);
    if (v != NULL) apply(v, volume, pitch, pan);
}

bool mgrt_aud_voice_active(uint32_t handle)
{
    PcVoice *v = voice(handle);
    return v != NULL && voice_busy(v);
}

/* --- songs ---------------------------------------------------------------------------------- */

bool mgrt_aud_song_play(const MgrtAudioAsset *a, bool repeat)
{
    if (!g_audio || a->format != MGRT_AUDIO_VORBIS) return false;
    mgrt_aud_song_stop();
    g_music = LoadMusicStreamFromMemory(".ogg", (const unsigned char *)(a + 1), (int)a->data_size);
    if (!IsMusicValid(g_music)) return false;
    g_music.looping = repeat;
    g_song_repeat = repeat;
    g_song_loaded = true;
    g_song_paused = false;
    g_song_ended = false;
    SetMusicVolume(g_music, g_song_volume);
    PlayMusicStream(g_music);
    return true;
}

void mgrt_aud_song_stop(void)
{
    if (!g_song_loaded) return;
    StopMusicStream(g_music);
    UnloadMusicStream(g_music);
    g_song_loaded = false;
}

void mgrt_aud_song_pause(bool paused)
{
    if (!g_song_loaded || g_song_paused == paused) return;
    if (paused) PauseMusicStream(g_music);
    else ResumeMusicStream(g_music);
    g_song_paused = paused;
}

void mgrt_aud_song_volume(float volume)
{
    g_song_volume = volume;
    if (g_song_loaded) SetMusicVolume(g_music, volume);
}

void mgrt_aud_song_repeat(bool repeat)
{
    g_song_repeat = repeat;
    if (g_song_loaded) g_music.looping = repeat;
}

bool mgrt_aud_song_active(void)
{
    return g_song_loaded && !g_song_ended;
}

uint32_t mgrt_aud_song_position_ms(void)
{
    return g_song_loaded ? (uint32_t)(GetMusicTimePlayed(g_music) * 1000.0f) : 0u;
}

static void pc_streams_update(void);

void mgrt_aud_update(void)
{
    int i;

    if (!g_audio) return;
    pc_streams_update();
    /* raylib Sounds do not loop: start a looping voice again when it has run out. */
    for (i = 0; i < MAX_VOICES; i++) {
        PcVoice *v = &g_voices[i];
        if (v->active && v->loop && !v->paused && !IsSoundPlaying(v->alias)) PlaySound(v->alias);
    }
    if (g_song_loaded && !g_song_ended) {
        UpdateMusicStream(g_music);
        if (!g_song_paused && !IsMusicStreamPlaying(g_music)) g_song_ended = true;
    }
}

/* --- sounds made by the game, streams (DynamicSoundEffectInstance) ------------------------- */

uint8_t mgrt_aud_sound_format(void) { return MGRT_AUDIO_PCM16; }

/* A raylib AudioStream (two sub-buffers of STREAM_FRAMES) fed from our own queue whenever a
 * sub-buffer is free: in each frame's update and right after a submit. With the queue empty
 * it gets silence, so it does not repeat stale samples. */
#define MAX_STREAMS   8
#define STREAM_FRAMES 1024

typedef struct {
    bool        used, playing, paused;
    AudioStream stream;
    int         channels;
    int16_t    *queue;          /* frames, interleaved */
    uint32_t    head, length, capacity;
    float       volume, pitch, pan;
} PcStream;

static PcStream g_streams[MAX_STREAMS];

static PcStream *pc_stream(uint32_t s)
{
    return g_audio && s < MAX_STREAMS && g_streams[s].used ? &g_streams[s] : NULL;
}

static void feed(PcStream *st)
{
    static int16_t chunk[STREAM_FRAMES * 2];
    while (st->playing && !st->paused && IsAudioStreamProcessed(st->stream)) {
        uint32_t n = st->length - st->head;
        if (n > STREAM_FRAMES) n = STREAM_FRAMES;
        memset(chunk, 0, sizeof(chunk));
        memcpy(chunk, st->queue + (size_t)st->head * (size_t)st->channels, (size_t)n * 2u * (size_t)st->channels);
        st->head += n;
        UpdateAudioStream(st->stream, chunk, STREAM_FRAMES);
    }
    if (st->head > 0 && st->head == st->length) st->head = st->length = 0;
}

uint32_t mgrt_aud_stream_open(uint32_t sample_rate, int channels)
{
    uint32_t i;
    if (!g_audio) return MGRT_NONE32;
    for (i = 0; i < MAX_STREAMS && g_streams[i].used; i++) {}
    if (i == MAX_STREAMS) return MGRT_NONE32;
    memset(&g_streams[i], 0, sizeof(g_streams[i]));
    SetAudioStreamBufferSizeDefault(STREAM_FRAMES);
    g_streams[i].stream = LoadAudioStream(sample_rate, 16, (unsigned int)channels);
    if (!IsAudioStreamValid(g_streams[i].stream)) return MGRT_NONE32;
    g_streams[i].used = true;
    g_streams[i].channels = channels;
    g_streams[i].volume = 1.0f;
    return i;
}

void mgrt_aud_stream_close(uint32_t s)
{
    PcStream *st = pc_stream(s);
    if (st == NULL) return;
    StopAudioStream(st->stream);
    UnloadAudioStream(st->stream);
    free(st->queue);
    st->used = false;
}

bool mgrt_aud_stream_submit(uint32_t s, const int16_t *frames, uint32_t count)
{
    PcStream *st = pc_stream(s);
    if (st == NULL) return false;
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
        if (grown == NULL) return false;
        st->queue = grown;
        st->capacity = cap;
    }
    memcpy(st->queue + (size_t)st->length * (size_t)st->channels, frames, (size_t)count * 2u * (size_t)st->channels);
    st->length += count;
    feed(st);
    return true;
}

uint32_t mgrt_aud_stream_queued(uint32_t s)
{
    PcStream *st = pc_stream(s);
    return st != NULL ? st->length - st->head : 0u;
}

void mgrt_aud_stream_play(uint32_t s)
{
    PcStream *st = pc_stream(s);
    if (st == NULL || st->playing) return;
    st->playing = true;
    st->paused = false;
    feed(st);   /* both sub-buffers before it starts */
    PlayAudioStream(st->stream);
}

void mgrt_aud_stream_pause(uint32_t s, bool paused)
{
    PcStream *st = pc_stream(s);
    if (st == NULL || !st->playing || st->paused == paused) return;
    if (paused) PauseAudioStream(st->stream);
    else ResumeAudioStream(st->stream);
    st->paused = paused;
}

void mgrt_aud_stream_stop(uint32_t s)
{
    PcStream *st = pc_stream(s);
    if (st == NULL) return;
    StopAudioStream(st->stream);
    st->playing = st->paused = false;
    st->head = st->length = 0;
}

void mgrt_aud_stream_set(uint32_t s, float volume, float pitch, float pan)
{
    PcStream *st = pc_stream(s);
    if (st == NULL) return;
    SetAudioStreamVolume(st->stream, volume);
    SetAudioStreamPitch(st->stream, powf(2.0f, pitch));
    SetAudioStreamPan(st->stream, pan);
}

/* called from mgrt_aud_update */
static void pc_streams_update(void)
{
    int i;
    for (i = 0; i < MAX_STREAMS; i++)
        if (g_streams[i].used) feed(&g_streams[i]);
}
