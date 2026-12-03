/* Interface between the portable core and a platform layer (runtime/platform/<name>/).
 * The core and the translated game code only use what is declared here.
 *
 * Modeled on rr_platform.h of the Godot Retro Runtime. It grows with the milestones: this
 * is what milestone 3 needs (boot, frame, clear, input); textures, quads, meshes, sound
 * and music follow with SpriteBatch, Model and the audio types. */
#ifndef MGRT_PLATFORM_H
#define MGRT_PLATFORM_H

#include <stdbool.h>
#include <stdint.h>

/* Platform ids, the same as in the Godot Retro Runtime and in the content packages. */
#define MGRT_PLATFORM_PC        1
#define MGRT_PLATFORM_DREAMCAST 2
#define MGRT_PLATFORM_PSP       3
#define MGRT_PLATFORM_WII       4
#define MGRT_PLATFORM_XBOX      5

/* The size of the screen the platform layer draws to. The game keeps its own back buffer
 * size (PreferredBackBufferWidth/Height); the scaling layer of the core maps it to this. */
#ifndef MGRT_SCREEN_WIDTH
#define MGRT_SCREEN_WIDTH  640
#define MGRT_SCREEN_HEIGHT 480
#endif

uint8_t mgrt_plat_id(void);

/* Called first thing in main, before the runtime starts. */
void     mgrt_plat_boot(void);
/* Opens the screen. `width` x `height` is the game's back buffer: the PC opens a window of
 * that size, the consoles use their fixed screen (the core scales, see mgrt_gfx_screen_size). */
bool     mgrt_plat_init(const char *title, int width, int height);
void     mgrt_plat_shutdown(void);
/* The user closed the window (PC); consoles return false. */
bool     mgrt_plat_should_quit(void);
/* A running clock in microseconds. */
uint64_t mgrt_plat_time_us(void);
/* Debug output (printf on the PC, the serial port on the consoles). */
void     mgrt_plat_log(const char *text);

/* --- files ---------------------------------------------------------------------------
 * Paths are relative to the data directory of the platform (where the content package is):
 * MGRT_DATA (environment) or "data" on the PC, /rd or /cd on the Dreamcast. */

typedef struct MgrtFile MgrtFile;

MgrtFile  *mgrt_plat_open(const char *path);          /* NULL if it does not exist */
uint32_t mgrt_plat_read(MgrtFile *file, void *buffer, uint32_t size);
bool     mgrt_plat_seek(MgrtFile *file, uint32_t offset);
uint32_t mgrt_plat_size(MgrtFile *file);
void     mgrt_plat_close(MgrtFile *file);

/* --- input --------------------------------------------------------------------------
 * In XNA's terms, so the framework needs no per-platform tables: buttons are bits of
 * Microsoft.Xna.Framework.Input.Buttons, keys are Microsoft.Xna.Framework.Input.Keys values
 * (Windows virtual key codes). Each platform maps its native codes to these. */

typedef struct {
    bool     connected;
    uint32_t buttons;                 /* XNA Buttons bits */
    float    left_x, left_y;          /* -1..1, y up as in XNA */
    float    right_x, right_y;
    float    left_trigger, right_trigger; /* 0..1 */
    /* GamePad.GetCapabilities: the XNA Buttons bits the pad has (sticks and triggers by their
     * virtual buttons: LeftThumbstickLeft for the left stick's x axis, ...), and whether it
     * can vibrate (SetVibration). */
    uint32_t has;
    bool     vibration;
} MgrtPadState;

/* MgrtPadState.has for the axes (their virtual buttons in XNA's Buttons). */
#define MGRT_HAS_LEFT_X        0x40200000u   /* LeftThumbstickRight | LeftThumbstickLeft */
#define MGRT_HAS_LEFT_Y        0x30000000u
#define MGRT_HAS_RIGHT_X       0x0C000000u
#define MGRT_HAS_RIGHT_Y       0x03000000u
#define MGRT_HAS_LEFT_TRIGGER  0x00800000u
#define MGRT_HAS_RIGHT_TRIGGER 0x00400000u

/* State of pad `index` (0..3). Raw values: dead zones are applied by the framework. */
void mgrt_plat_pad_state(int index, MgrtPadState *out);
/* GamePad.SetVibration: the low (left) and high (right) frequency motors, 0..1, until the
 * next call. False when the pad cannot vibrate. */
bool mgrt_plat_pad_vibrate(int index, float left, float right);
/* Whether an XNA key is held. Platforms without a keyboard return false. */
bool mgrt_plat_key_down(int xna_key);

/* The mouse. Buttons: bit 0 left, 1 right, 2 middle, 3 XButton1, 4 XButton2. */
typedef struct {
    bool     present;
    float    x, y;                    /* screen pixels (the space of mgrt_gfx_screen_size) */
    uint32_t buttons;
    int32_t  wheel, hwheel;           /* summed since start, 120 per notch as in XNA */
} MgrtMouseState;

void mgrt_plat_mouse_state(MgrtMouseState *out);
void mgrt_plat_mouse_set(float x, float y);
void mgrt_plat_mouse_visible(bool visible);
/* Once per frame, after the frame is shown: input that comes as movement (wheel, a mouse
 * that reports deltas) is summed here. */
void mgrt_plat_input_frame(void);

/* --- graphics -----------------------------------------------------------------------
 * Frame order: begin_frame (clears to the colour), set_state / draw_quad calls in drawing
 * order, end_frame (shows the frame and waits for the next vertical blank). */

/* The game changed its back buffer size (GraphicsDeviceManager.ApplyChanges): a window may
 * follow it (PC); a fixed screen ignores it (the scaling layer adapts). */
void mgrt_plat_resize(int width, int height);

/* The size of the screen in pixels (what draw_quad coordinates refer to). */
void mgrt_gfx_screen_size(int *width, int *height);

/* `clear_rgba` is 0xRRGGBBAA. */
void mgrt_gfx_begin_frame(uint32_t clear_rgba);
void mgrt_gfx_end_frame(void);

/* A texture asset of the content package (docs/package-format.md, type 1): the header and the
 * pixels in this platform's format. The platform copies the pixels (video memory); the block
 * may be freed when mgrt_gfx_texture_load returns. */
typedef struct {
    uint16_t stored_width, stored_height;
    uint16_t content_width, content_height;
    uint16_t width, height;
    uint8_t  format;   /* 1 RGBA8, 2 RGB565, 3 ARGB1555, 4 ARGB4444 */
    uint8_t  flags;    /* bit 0: premultiplied alpha */
    uint16_t stored_rows; /* rows of pixels in the asset; 0: stored_height */
} MgrtTextureAsset;

#define MGRT_TEX_RGBA8    1
#define MGRT_TEX_RGB565   2
#define MGRT_TEX_ARGB1555 3
#define MGRT_TEX_ARGB4444 4
#define MGRT_NONE32       0xFFFFFFFFu

/* Returns a handle, or MGRT_NONE32 if the platform cannot take it. */
uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture);
void     mgrt_gfx_texture_unload(uint32_t handle);

/* Textures the game creates at run time (new Texture2D(device, w, h) + SetData): whether the
 * platform takes MGRT_TEX_RGBA8 (else the core converts to RGB565/ARGB1555/ARGB4444), whether
 * stored sides must be powers of two, and the smallest/largest stored side. */
typedef struct {
    bool     rgba8;
    bool     pow2;
    uint16_t min_size, max_size;
    bool     cube_maps;   /* mgrt_gfx_cube_load works (else the core makes sphere maps) */
} MgrtTextureCaps;

/* TextureCube: `size` x `size` RGBA8 faces in XNA's order (PositiveX, NegativeX, PositiveY,
 * NegativeY, PositiveZ, NegativeZ), each top row first, one after the other. Returns a handle
 * for MgrtState3D.env_map, or MGRT_NONE32. Only when MgrtTextureCaps.cube_maps. */
uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba);
void     mgrt_gfx_cube_unload(uint32_t cube);
void mgrt_gfx_texture_caps(MgrtTextureCaps *caps);

/* Replaces the pixels of a texture with ones of the same stored size and format (SetData).
 * Returns false when it cannot; the core then unloads and loads. */
bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture);

/* Render targets (RenderTarget2D): a texture the following quads and 3D draws go into, of at
 * least width x height; *stored_w/h is its stored size (content top left, as with texture
 * assets). The handle is a texture handle (drawable, unloaded with mgrt_gfx_texture_unload). */
uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h);
/* MGRT_NONE32: the screen again. Coordinates in a target are its pixels (no scaling layer). */
void mgrt_gfx_set_target(uint32_t target);
/* Clears colour (0xRRGGBBAA) and depth inside x0, y0 .. x1, y1 of the current target. */
void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1);
/* Reads width x height RGBA pixels (top row first) of a target; false if it cannot. */
bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height);

/* Render state of the quads that follow (XNA's BlendState / SamplerState). */
#define MGRT_BLEND_OPAQUE           0  /* One, Zero */
#define MGRT_BLEND_ALPHA            1  /* One, InverseSourceAlpha (premultiplied alpha) */
#define MGRT_BLEND_ADDITIVE         2  /* SourceAlpha, One */
#define MGRT_BLEND_NONPREMULTIPLIED 3  /* SourceAlpha, InverseSourceAlpha */
void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap);

/* Clip rectangle for the quads that follow, in screen pixels (x0, y0 inclusive, x1, y1
 * exclusive): the game's viewport inside its back buffer, mapped by the scaling layer. Nothing
 * is drawn outside it, as nothing is drawn outside a viewport in XNA. A platform that cannot
 * clip in hardware clips axis-aligned quads itself. */
void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1);

/* One quad in screen pixels. Corners: top left, top right, bottom right, bottom left, as x,y
 * pairs; `uv` in the same order, 0..1 over the stored texture. `texture` is a handle or
 * MGRT_NONE32 for a plain colour. `rgba` is 0xRRGGBBAA and tints the texture. Quads are drawn
 * in call order over each other. */
void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba);

/* --- 3D (BasicEffect, runtime/core/mgrt_3d.c) -------------------------------------------
 * The core transforms, lights (BasicEffect's vertex lighting), culls and expands primitives;
 * the platform rasterizes. Vertices are in clip space with XNA's convention: visible when
 * -w <= x, y <= w and 0 <= z <= w (z/w is the depth, 0 near). The platform clips. */
typedef struct {
    float x, y, z, w;
    float u, v;          /* 0..1 over the stored texture (may repeat with wrap) */
    float diffuse[4];    /* premultiplied rgba, not clamped (may exceed 1) */
    float specular[3];   /* added after texturing: rgb += specular * a */
    float fog;           /* 0..1: rgb = lerp(rgb, fog_color * a, fog) */
    float u2, v2;        /* the second texture's coordinates (MgrtState3D.texture2) */
    float env[4];        /* EnvironmentMapEffect: reflection direction (world), amount (lerp) */
} MgrtVertex3D;

#define MGRT_DEPTH_NONE  0   /* DepthStencilState.None */
#define MGRT_DEPTH_READ  1   /* DepthRead: test (less or equal), no write */
#define MGRT_DEPTH_WRITE 2   /* Default: test and write */

typedef struct {
    int   depth;
    float viewport[4];   /* x, y, width, height of the viewport in screen pixels */
    float fog_color[3];
    /* AlphaTestEffect, as MonoGame's pixel shader evaluates it on the pixel's alpha `a`
     * (texture * diffuse, before fog), keeping the pixel when the result is >= 0:
     *   MGRT_ALPHA_TEST_LESS:  (a < test[0]) ? test[2] : test[3]
     *   MGRT_ALPHA_TEST_EQUAL: (|a - test[0]| < test[1]) ? test[2] : test[3]
     * MGRT_ALPHA_TEST_NONE keeps every pixel. */
    int   alpha_mode;
    float alpha_test[4];
    /* DualTextureEffect: a second texture (handle, or MGRT_NONE32) at u2, v2. The pixel is
     * rgb = 2 * t1.rgb * t2.rgb * diffuse.rgb, a = t1.a * t2.a * diffuse.a, before specular
     * and fog. */
    uint32_t texture2;
    bool     linear2, wrap2;   /* its sampler (SamplerStates[1]) */
    /* EnvironmentMapEffect: env_map is a cube (mgrt_gfx_cube_load) when env_is_cube, else a 2D
     * sphere map texture the core made from the cube (MgrtVertex3D.env gives its coordinates:
     * mgrt_env_sphere_uv). Per pixel: e = env(dir) * a; rgb = lerp(rgb, e.rgb, env[3]);
     * rgb += env_specular * e.a; before fog. MGRT_NONE32: no environment map. */
    uint32_t env_map;
    bool     env_is_cube;
    float    env_specular[3];
} MgrtState3D;

/* World-space sphere map coordinates of a reflection direction (the layout the core's sphere
 * maps have: the direction +Z in the middle, -Z on the rim). */
void mgrt_env_sphere_uv(const float *dir, float *u, float *v);

#define MGRT_ALPHA_TEST_NONE  0
#define MGRT_ALPHA_TEST_LESS  1
#define MGRT_ALPHA_TEST_EQUAL 2

#define MGRT_PRIM_TRIANGLES 0
#define MGRT_PRIM_LINES     1

/* `vertex_count` shaded vertices (each used once or more) and `index_count` indices into
 * them: triangles (3 each, already culled) or lines (2 each). Blend and sampler state come
 * from mgrt_gfx_set_state. `texture` is a handle or MGRT_NONE32. Drawn in call order with the
 * quads; the depth buffer is cleared when a frame begins. */
void mgrt_gfx_draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                      const uint32_t *indices, int index_count, const MgrtState3D *state);

/* A BasicEffect draw as it comes from the game, for platforms that transform and light in
 * hardware (BasicEffect's vertex lighting; no fog, no lighting together with vertex colours).
 * Matrices are XNA's (row vectors, M11 first). Indices are already at the draw's first one. */
typedef struct {
    int            primitive;        /* XNA PrimitiveType: 0 TriangleList, 1 TriangleStrip, 2 LineList, 3 LineStrip */
    int            primitive_count;
    const uint8_t *vertices;         /* the first vertex of the draw */
    int            vertex_count, stride;
    int            position, normal, texture, color;   /* byte offsets in a vertex, -1 absent */
    const void    *indices;          /* NULL: vertex i is vertices[i] */
    int            index_size;       /* 2 or 4 */
    const float   *world, *view, *projection, *wvp;
    float          eye[3];           /* the camera's position (world) */
    bool           lighting, vertex_color;
    float          diffuse[4];       /* rgb premultiplied by alpha, alpha */
    float          emissive[3];      /* (emissive + ambient * diffuse) * alpha when lit */
    float          specular[3], specular_power;
    float          light_dir[3][3], light_diffuse[3][3], light_specular[3][3];
    uint32_t       texture_handle;   /* a handle or MGRT_NONE32 */
    float          us, vs;           /* texture coordinates times these: the stored texture */
    int            cull;             /* 0 none, 1 clockwise faces, 2 counter-clockwise faces */
} MgrtDraw3D;

/* Draws it with `state` (texture2 and env_map are none) and the blend and sampler state of
 * mgrt_gfx_set_state; false: not done (the core then shades it itself). */
bool mgrt_gfx_draw_3d_direct(const MgrtDraw3D *draw, const MgrtState3D *state);

/* A line of text drawn over the frames from now on (profiling); NULL removes it. */
void mgrt_gfx_overlay(const char *text);

/* --- saves (runtime/core/mgrt_save.c) ----------------------------------------------------
 * The game's saved files are one block (the core's format) the platform keeps: PC a file,
 * Dreamcast a file on the VMU. load: a malloc'd copy, false when there is none yet. store:
 * replaces the block; false when it cannot (no VMU, full). */
bool mgrt_plat_save_load(void **data, uint32_t *size);
bool mgrt_plat_save_store(const void *data, uint32_t size);

/* --- audio --------------------------------------------------------------------------
 * A sound or song asset of the content package (docs/package-format.md, types 3 and 4): the
 * header, then the data in this platform's format. Volumes are 0..1 (linear, as XNA), pitch
 * in octaves (-1..1, XNA's SoundEffect.Pitch), pan -1 (left) .. 1 (right). Platforms without
 * sound return MGRT_NONE32 / false and the framework carries on silently. */
typedef struct {
    uint32_t sample_rate;
    uint16_t channels;
    uint8_t  format;      /* MGRT_AUDIO_* */
    uint8_t  pad;
    uint32_t frames;
    uint32_t loop_start, loop_length;
    uint32_t duration_ms;
    uint32_t data_size;
    uint32_t reserved;
} MgrtAudioAsset;

#define MGRT_AUDIO_PCM16        1
#define MGRT_AUDIO_AICA_ADPCM   2
#define MGRT_AUDIO_VORBIS       3
#define MGRT_AUDIO_PCM16_PLANAR 4

/* Sound effects: the platform copies the samples (into sound memory); the asset block may be
 * freed afterwards. */
uint32_t mgrt_aud_sound_load(const MgrtAudioAsset *sound);
void     mgrt_aud_sound_unload(uint32_t sound);
/* Plays a sound on a free voice. Returns the voice, or MGRT_NONE32 if none is free. A voice
 * handle stays unique: once its sound has ended, calls with it do nothing. */
uint32_t mgrt_aud_play(uint32_t sound, float volume, float pitch, float pan, bool loop);
void     mgrt_aud_voice_stop(uint32_t voice);
void     mgrt_aud_voice_pause(uint32_t voice, bool paused);
void     mgrt_aud_voice_set(uint32_t voice, float volume, float pitch, float pan);
/* Playing or paused: true; ended or stopped: false. */
bool     mgrt_aud_voice_active(uint32_t voice);

/* One song at a time, streamed from the asset, which stays valid while it plays. */
bool     mgrt_aud_song_play(const MgrtAudioAsset *song, bool repeat);
void     mgrt_aud_song_stop(void);
void     mgrt_aud_song_pause(bool paused);
void     mgrt_aud_song_volume(float volume);
void     mgrt_aud_song_repeat(bool repeat);
/* Playing or paused: true; ended (without repeat) or stopped: false. */
bool     mgrt_aud_song_active(void);
uint32_t mgrt_aud_song_position_ms(void);
/* Called once per frame (streams, looping). */
void     mgrt_aud_update(void);

/* The format the platform wants for sounds the game makes from PCM (new SoundEffect(byte[]
 * ...)): MGRT_AUDIO_PCM16 or MGRT_AUDIO_PCM16_PLANAR; the core converts to it. */
uint8_t  mgrt_aud_sound_format(void);

/* Streams (DynamicSoundEffectInstance): 16-bit PCM, channels interleaved, queued by the game
 * and played in order; while the queue is empty the stream plays silence. queued: the frames
 * submitted but not yet handed to the sound hardware. */
uint32_t mgrt_aud_stream_open(uint32_t sample_rate, int channels);
void     mgrt_aud_stream_close(uint32_t stream);
bool     mgrt_aud_stream_submit(uint32_t stream, const int16_t *frames, uint32_t count);
uint32_t mgrt_aud_stream_queued(uint32_t stream);
void     mgrt_aud_stream_play(uint32_t stream);
void     mgrt_aud_stream_pause(uint32_t stream, bool paused);
/* stops and empties the queue */
void     mgrt_aud_stream_stop(uint32_t stream);
void     mgrt_aud_stream_set(uint32_t stream, float volume, float pitch, float pan);

/* Saves the frame that is being drawn (call before mgrt_gfx_end_frame). Debug aid for the
 * tests; platforms without a place to write to return false. */
bool mgrt_plat_screenshot(const char *path);

#endif
