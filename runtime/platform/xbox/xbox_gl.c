/* Xbox graphics on OpenGL ES 1.1: nxdk-gles11 (https://github.com/Ryzee119/nxdk-gles11, the
 * pinned copy `make nxdk-gles11` fetches), which drives the NV2A through nxdk's pbkit. The
 * screen is 640 x 480 (480p by the console's settings), where the console set to widescreen is
 * reported 4/3 as wide and drawn squeezed (as on the Wii), or 1280 x 720 where 720p is on. The core's scaling layer fits the game's back buffer into it, and
 * quads arrive in screen pixels.
 *
 * Quads are batched in an array and drawn when the state changes. Textures are RGBA8, powers
 * of two up to 1024 (the baker's rule; the library swizzles them). Render targets are textures
 * attached to a framebuffer object with a depth buffer of their own (the library draws into one
 * as into the screen, the top row first, which is how every other texture is stored).
 * MGRT_PROFILE: the profile's text at the top of the screen.
 *
 * 3D: the core's clip-space vertices go in as they are (x, y, z, w) with a projection that
 * only turns XNA's depth (0..w) into OpenGL's (-w..w); the NV2A clips. Passes after the
 * surface, at the same depth: the second texture of DualTextureEffect (2 * source *
 * destination), specular (added), the environment sphere map (added; the surface was drawn
 * times 1 - amount) and its specular (added, times the map's alpha), fog (blended toward the
 * fog colour). The alpha test is OpenGL's. */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define GL_GLEXT_PROTOTYPES
#include <GLES/gl.h>
#include <GLES/glext.h>
#include <hal/video.h>

#include "gles_private.h"   /* nxdk-gles11: a target's pixels (glReadPixels reads the screen only) */
#include "xgux.h"

#include "../../core/mgrt_core.h"
#include "../../core/mgrt_platform.h"
#include "xbox_gfx.h"

static int g_screen_w = 640, g_screen_h = 480;   /* the video mode: 1280 x 720 with 720p */
#define MAX_SIDE 1024

#define MAX_TEXTURES 512
#define BATCH_VERTS  (6 * 1024)

typedef struct {
    float   x, y;
    float   u, v;
    uint8_t rgba[4];
} Vertex;

typedef struct {
    GLuint   id;       /* 0: free slot */
    uint16_t width, height;
    GLuint   fbo, depth;   /* a render target's */
    bool     target;
} Texture;

static Texture g_textures[MAX_TEXTURES];
static Vertex  g_batch[BATCH_VERTS];
static int     g_batch_used;

static int      g_logical_w = 640;        /* what the core sees: wider when the console is 16:9 */
static float    g_sx = 1.0f;              /* logical x to pixels */
static int      g_blend = MGRT_BLEND_ALPHA;
static bool     g_linear = true, g_wrap;
static uint32_t g_state = 0xFFFFFFFFu;    /* texture + 1, blend, filter, wrap (see apply_state) */
static bool     g_in_frame, g_drawn;      /* g_drawn: the GPU may still read textures */
static uint32_t g_target = MGRT_NONE32;
static int      g_cur_w = 640, g_cur_h = 480;             /* the size of what is drawn into, logical */
static int      g_clip[4] = { 0, 0, 640, 480 };           /* x0, y0, x1, y1, logical */

static Texture *texture_of(uint32_t handle)
{
    return handle < MAX_TEXTURES && g_textures[handle].id != 0 ? &g_textures[handle] : NULL;
}

/* The GPU reads textures when it gets to a draw, later than the call: before one changes or
 * goes, what was drawn with it has to be through. */
static void batch_flush(void);
static void settle(void)
{
    if (!g_in_frame || !g_drawn) return;
    batch_flush();
    glFinish();
    g_drawn = false;
}

/* --- rectangles ------------------------------------------------------------------------------
 * Logical coordinates (y down) to OpenGL's window (pixels, y up from the bottom of the screen
 * or the target). */

static int px(int x)
{
    return g_target == MGRT_NONE32 ? (int)((float)x * g_sx + 0.5f) : x;
}

static void set_scissor(int x0, int y0, int x1, int y1)
{
    const int a = px(x0), b = px(x1);
    glScissor(a, g_cur_h - y1, b - a, y1 - y0);
}

static void set_viewport(int x, int y, int w, int h)
{
    const int a = px(x), b = px(x + w);
    glViewport(a, g_cur_h - (y + h), b - a, h);
}

/* Quads: logical pixels, the top left at 0, 0. */
static void set_projection_2d(void)
{
    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    glOrthof(0.0f, (float)g_cur_w, (float)g_cur_h, 0.0f, -1.0f, 1.0f);
    glMatrixMode(GL_MODELVIEW);
    glLoadIdentity();
    set_viewport(0, 0, g_cur_w, g_cur_h);
}

/* --- start ------------------------------------------------------------------------------------ */

bool xbox_gfx_init(void)
{
    /* 720p where the console offers it (an HD AV pack and 720p switched on in the dashboard);
     * 640 x 480 else, which nxdk makes 480p by the same settings */
#ifndef MGRT_XBOX_NO_720P
    if (XVideoSetMode(1280, 720, 32, REFRESH_DEFAULT)) {
        g_screen_w = 1280;
        g_screen_h = 720;
        g_logical_w = 1280;
    } else
#endif
    {
        XVideoSetMode(640, 480, 32, REFRESH_DEFAULT);
        if ((XVideoGetEncoderSettings() & VIDEO_WIDESCREEN) != 0) {
            g_logical_w = (g_screen_h * 16 / 9 + 1) & ~1;
            g_sx = (float)g_screen_w / (float)g_logical_w;
        }
    }
    glContextInit(g_screen_w, g_screen_h);
    glSwapInterval(1);
    g_cur_w = g_logical_w;
    g_cur_h = g_screen_h;
    g_clip[2] = g_logical_w;
    g_clip[3] = g_screen_h;
    glEnable(GL_SCISSOR_TEST);
    glDisable(GL_DEPTH_TEST);
    /* on, then off: the library's start state says "off" without telling the GPU, whose culling
     * pbkit left on (a plain glDisable changes nothing) */
    glEnable(GL_CULL_FACE);
    glDisable(GL_CULL_FACE);
    glDisable(GL_LIGHTING);
    glShadeModel(GL_SMOOTH);
    glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_MODULATE);
    glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
    glEnableClientState(GL_VERTEX_ARRAY);
    glEnableClientState(GL_COLOR_ARRAY);
    set_projection_2d();
    return true;
}

void xbox_gfx_shutdown(void)
{
    glFinish();
}

void mgrt_gfx_screen_size(int *width, int *height)
{
    *width = g_logical_w;
    *height = g_screen_h;
}

/* --- batches ---------------------------------------------------------------------------------- */

/* Before a draw: room in the library's staging arena for its vertex arrays, which the library
 * copies there (the NV2A reads them from contiguous memory), starting again at the front when
 * one does not fit.
 * - Each draw's data starts on a page of its own. In xemu a draw now and then got the vertices
 *   that had been at its place in the arena before (sprites missing or misplaced for a frame)
 *   when the CPU wrote the next draw's data into a page the GPU thread was reading for the
 *   last one.
 * - The arena is started again here, after the GPU has drawn what it was given, and with a
 *   margin: the library compares the unrounded size and then allocates the size rounded up to
 *   32 bytes; where the difference decides, the allocation fails and the draw is dropped. */
static void staging_room(size_t bytes, int arrays)
{
    arena_t *arena = &gliGetContext()->staging_arena;
    arena->used = (arena->used + 4095u) & ~(size_t)4095u;
    if (arena->used > arena->size) arena->used = arena->size;
    if (arena_available(arena) < bytes + (size_t)arrays * 64u) {
        glFinish();
        arena_reset(arena);
    }
}

static void batch_flush(void)
{
    if (g_batch_used == 0) return;
    staging_room((size_t)g_batch_used * sizeof(Vertex), 3);
    glVertexPointer(2, GL_FLOAT, sizeof(Vertex), &g_batch[0].x);
    glTexCoordPointer(2, GL_FLOAT, sizeof(Vertex), &g_batch[0].u);
    glColorPointer(4, GL_UNSIGNED_BYTE, sizeof(Vertex), g_batch[0].rgba);
    glDrawArrays(GL_TRIANGLES, 0, g_batch_used);
    g_batch_used = 0;
    g_drawn = true;
}

/* --- state ------------------------------------------------------------------------------------ */

void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap)
{
    g_blend = blend;
    g_linear = linear_filter;
    g_wrap = wrap;
}

static void bind_texture(uint32_t texture, bool linear, bool wrap)
{
    const Texture *t = texture_of(texture);
    if (t == NULL) {
        glDisable(GL_TEXTURE_2D);
        glDisableClientState(GL_TEXTURE_COORD_ARRAY);
        return;
    }
    glEnable(GL_TEXTURE_2D);
    glEnableClientState(GL_TEXTURE_COORD_ARRAY);
    glBindTexture(GL_TEXTURE_2D, t->id);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, linear ? GL_LINEAR : GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, linear ? GL_LINEAR : GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, wrap ? GL_REPEAT : GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, wrap ? GL_REPEAT : GL_CLAMP_TO_EDGE);
}

static void blend_for(int blend)
{
    switch (blend) {
    case MGRT_BLEND_OPAQUE:
        glDisable(GL_BLEND);
        break;
    case MGRT_BLEND_ADDITIVE:
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE);
        break;
    case MGRT_BLEND_NONPREMULTIPLIED:
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
        break;
    default:   /* premultiplied alpha: One, InverseSourceAlpha */
        glEnable(GL_BLEND);
        glBlendFunc(GL_ONE, GL_ONE_MINUS_SRC_ALPHA);
        break;
    }
}

static void apply_state(uint32_t texture)
{
    const Texture *t = texture_of(texture);
    const uint32_t state = (t != NULL ? texture + 1u : 0u) | ((uint32_t)g_blend << 16) | (g_linear ? 1u << 20 : 0u) |
                           (g_wrap ? 1u << 21 : 0u);
    if (state == g_state) return;
    batch_flush();
    bind_texture(texture, g_linear, g_wrap);
    blend_for(g_blend);
    g_state = state;
}

void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1)
{
    batch_flush();
    if (x0 < 0) x0 = 0;
    if (y0 < 0) y0 = 0;
    if (x1 > g_cur_w) x1 = g_cur_w;
    if (y1 > g_cur_h) y1 = g_cur_h;
    if (x1 <= x0 || y1 <= y0) { x0 = y0 = 0; x1 = y1 = 0; }
    g_clip[0] = x0; g_clip[1] = y0; g_clip[2] = x1; g_clip[3] = y1;
    set_scissor(x0, y0, x1, y1);
}

/* --- frames ----------------------------------------------------------------------------------- */

static void draw_into(uint32_t target);

void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1)
{
    batch_flush();
    if (x1 <= x0 || y1 <= y0) return;
    /* Clear ignores the clip rectangle (as MonoGame's) */
    set_scissor(x0, y0, x1, y1);
    glClearColor((float)(rgba >> 24) / 255.0f, (float)((rgba >> 16) & 0xFFu) / 255.0f,
                 (float)((rgba >> 8) & 0xFFu) / 255.0f, (float)(rgba & 0xFFu) / 255.0f);
    glClearDepthf(1.0f);
    glDepthMask(GL_TRUE);
    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT | GL_STENCIL_BUFFER_BIT);
    glDepthMask(GL_FALSE);
    set_scissor(g_clip[0], g_clip[1], g_clip[2], g_clip[3]);
    g_drawn = true;
}

void mgrt_gfx_begin_frame(uint32_t clear_rgba)
{
    int x0, y0, x1, y1;
    g_in_frame = true;
    g_batch_used = 0;
    g_state = 0xFFFFFFFFu;
    draw_into(MGRT_NONE32);
    /* the game's clear colour over its back buffer, black around it */
    mgrt_core_screen_rect(&x0, &y0, &x1, &y1);
    if (x0 < 0) x0 = 0;
    if (y0 < 0) y0 = 0;
    if (x1 > g_logical_w) x1 = g_logical_w;
    if (y1 > g_screen_h) y1 = g_screen_h;
    if (x0 > 0 || y0 > 0 || x1 < g_logical_w || y1 < g_screen_h) {
        mgrt_gfx_clear(0x000000FFu, 0, 0, g_logical_w, g_screen_h);
        mgrt_gfx_clear(clear_rgba | 0xFFu, x0, y0, x1, y1);
    } else {
        mgrt_gfx_clear(clear_rgba | 0xFFu, 0, 0, g_logical_w, g_screen_h);
    }
}

/* The profile's text: nxdk's 8 x 16 font drawn into a texture (four lines of 80 characters),
 * drawn over each frame. */
static const unsigned char g_font[] = {
#include <hal/font_unscii_16.h>
};

#define OVERLAY_W     1024
#define OVERLAY_H     64
#define OVERLAY_COLS  80
static GLuint g_overlay;
static bool   g_overlay_on;

static void draw_overlay(void)
{
    static const float uv[8] = { 0.0f, 0.0f, 640.0f / OVERLAY_W, 0.0f, 640.0f / OVERLAY_W, 1.0f, 0.0f, 1.0f };
    static const int order[6] = { 0, 1, 3, 1, 2, 3 };
    const float      w = g_screen_h > 480 ? 640.0f : (float)g_logical_w;   /* (pixel for pixel at 720p) */
    const float      xy[8] = { 0.0f, 0.0f, w, 0.0f, w, (float)OVERLAY_H, 0.0f, (float)OVERLAY_H };
    int              i;
    if (!g_overlay_on) return;
    batch_flush();
    mgrt_gfx_set_clip(0, 0, g_logical_w, g_screen_h);
    glEnable(GL_TEXTURE_2D);
    glEnableClientState(GL_TEXTURE_COORD_ARRAY);
    glBindTexture(GL_TEXTURE_2D, g_overlay);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    for (i = 0; i < 6; i++) {
        Vertex *o = &g_batch[i];
        o->x = xy[order[i] * 2]; o->y = xy[order[i] * 2 + 1];
        o->u = uv[order[i] * 2]; o->v = uv[order[i] * 2 + 1];
        memset(o->rgba, 255, 4);
    }
    g_batch_used = 6;
    batch_flush();
    g_state = 0xFFFFFFFFu;
}

void mgrt_gfx_overlay(const char *text)
{
    uint32_t *pixels;
    int       i, n = text != NULL ? (int)strlen(text) : 0;
    g_overlay_on = false;
    if (n == 0) return;
    pixels = (uint32_t *)malloc(OVERLAY_W * OVERLAY_H * 4);
    if (pixels == NULL) return;
    for (i = 0; i < OVERLAY_W * OVERLAY_H; i++) pixels[i] = 0x80000000u;   /* half transparent black */
    for (i = 0; i < n && i < 4 * OVERLAY_COLS; i++) {
        const unsigned char *glyph = &g_font[(unsigned char)text[i] * 16];
        const int            cx = (i % OVERLAY_COLS) * 8, cy = (i / OVERLAY_COLS) * 16;
        int                  row, col;
        for (row = 0; row < 16; row++)
            for (col = 0; col < 8; col++)
                if (glyph[row] & (0x80 >> col)) pixels[(cy + row) * OVERLAY_W + cx + col] = 0xFFFFFFFFu;
    }
    settle();
    if (g_overlay == 0) glGenTextures(1, &g_overlay);
    glBindTexture(GL_TEXTURE_2D, g_overlay);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, OVERLAY_W, OVERLAY_H, 0, GL_RGBA, GL_UNSIGNED_BYTE, pixels);
    free(pixels);
    g_state = 0xFFFFFFFFu;
    g_overlay_on = true;
}

void mgrt_gfx_end_frame(void)
{
    uint64_t t0 = 0;
    if (!g_in_frame) return;
    if (g_target != MGRT_NONE32) draw_into(MGRT_NONE32);
    batch_flush();
    draw_overlay();
    if (g_mgrt_profile) t0 = mgrt_plat_time_us();
    glFlipNV2A();   /* waits for the GPU and the vertical blank */
    if (g_mgrt_profile) mgrt_profile_add(MGRT_PROF_WAIT, mgrt_plat_time_us() - t0);
    g_in_frame = false;
    g_drawn = false;
}

/* One quad in screen pixels, as two triangles (top left, top right, bottom right, bottom left). */
void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba)
{
    static const int order[6] = { 0, 1, 3, 1, 2, 3 };
    Vertex          *out;
    int              i;

    apply_state(texture);
    if (g_batch_used + 6 > BATCH_VERTS) batch_flush();
    out = &g_batch[g_batch_used];
    g_batch_used += 6;
    for (i = 0; i < 6; i++) {
        const int c = order[i];
        out[i].x = xy[c * 2];
        out[i].y = xy[c * 2 + 1];
        out[i].u = uv[c * 2];
        out[i].v = uv[c * 2 + 1];
        out[i].rgba[0] = (uint8_t)(rgba >> 24);
        out[i].rgba[1] = (uint8_t)(rgba >> 16);
        out[i].rgba[2] = (uint8_t)(rgba >> 8);
        out[i].rgba[3] = (uint8_t)rgba;
    }
}

/* --- textures --------------------------------------------------------------------------------- */

void mgrt_gfx_texture_caps(MgrtTextureCaps *caps)
{
    caps->rgba8 = true;
    caps->pow2 = true;
    caps->min_size = 4;
    caps->max_size = MAX_SIDE;
    caps->cube_maps = false;
}

static bool usable(const MgrtTextureAsset *a)
{
    const uint32_t w = a->stored_width, h = a->stored_height;
    return a->format >= MGRT_TEX_RGBA8 && a->format <= MGRT_TEX_ARGB4444 && w >= 4 && h >= 4 && w <= MAX_SIDE && h <= MAX_SIDE && (w & (w - 1)) == 0 &&
           (h & (h - 1)) == 0 && (a->stored_rows == 0 || a->stored_rows == h);
}

static int free_slot(void)
{
    int i;
    for (i = 0; i < MAX_TEXTURES; i++)
        if (g_textures[i].id == 0) return i;
    mgrt_plat_log("mgrt: more than 512 textures\n");
    return -1;
}

/* The 16-bit formats (XBOX_TEXTURES=16) stay 16 bits in the NV2A's memory. The package has
 * them as the NV2A does (ARGB1555, ARGB4444), and the pinned library copies 16-bit pixels as
 * they are, so they go in under OpenGL's names for its own (RGBA5551, RGBA4444) unchanged. */
static bool upload(GLuint id, int w, int h, int format, const void *pixels)
{
    glBindTexture(GL_TEXTURE_2D, id);
    switch (format) {
    case MGRT_TEX_RGB565:   glTexImage2D(GL_TEXTURE_2D, 0, GL_RGB, w, h, 0, GL_RGB, GL_UNSIGNED_SHORT_5_6_5, pixels); break;
    case MGRT_TEX_ARGB1555: glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, w, h, 0, GL_RGBA, GL_UNSIGNED_SHORT_5_5_5_1, pixels); break;
    case MGRT_TEX_ARGB4444: glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, w, h, 0, GL_RGBA, GL_UNSIGNED_SHORT_4_4_4_4, pixels); break;
    default:                glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, w, h, 0, GL_RGBA, GL_UNSIGNED_BYTE, pixels); break;
    }
    g_state = 0xFFFFFFFFu;
    return glGetError() == GL_NO_ERROR;
}

uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture)
{
    Texture *t;
    int      slot;
    if (!usable(texture)) return MGRT_NONE32;
    slot = free_slot();
    if (slot < 0) return MGRT_NONE32;
    t = &g_textures[slot];
    batch_flush();
    while (glGetError() != GL_NO_ERROR) { }
    glGenTextures(1, &t->id);
    if (t->id == 0 || !upload(t->id, texture->stored_width, texture->stored_height, (int)texture->format, texture + 1)) {
        mgrt_plat_log("mgrt: no memory for a texture\n");
        if (t->id != 0) glDeleteTextures(1, &t->id);
        t->id = 0;
        return MGRT_NONE32;
    }
    t->width = texture->stored_width;
    t->height = texture->stored_height;
    t->target = false;
    t->fbo = t->depth = 0;
    return (uint32_t)slot;
}

bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture)
{
    Texture *t = texture_of(handle);
    if (t == NULL || t->target || !usable(texture) || t->width != texture->stored_width || t->height != texture->stored_height)
        return false;
    settle();
    while (glGetError() != GL_NO_ERROR) { }
    return upload(t->id, t->width, t->height, (int)texture->format, texture + 1);
}

void mgrt_gfx_texture_unload(uint32_t handle)
{
    Texture *t = texture_of(handle);
    if (t == NULL) return;
    if (handle == g_target) mgrt_gfx_set_target(MGRT_NONE32);
    settle();
    if (t->target) {
        glDeleteFramebuffersOES(1, &t->fbo);
        glDeleteRenderbuffersOES(1, &t->depth);
    }
    glDeleteTextures(1, &t->id);
    memset(t, 0, sizeof(*t));
    g_state = 0xFFFFFFFFu;
}

uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba) { (void)size; (void)rgba; return MGRT_NONE32; }
void     mgrt_gfx_cube_unload(uint32_t cube) { (void)cube; }

/* --- render targets --------------------------------------------------------------------------- */

static uint32_t next_pow2(uint32_t v, uint32_t min)
{
    uint32_t p = min;
    while (p < v) p <<= 1;
    return p;
}

uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h)
{
    const uint32_t sw = next_pow2((uint32_t)width, 16), sh = next_pow2((uint32_t)height, 16);
    Texture       *t;
    void          *zero;
    int            slot;
    bool           ok;
    if (width <= 0 || height <= 0 || sw > MAX_SIDE || sh > MAX_SIDE) return MGRT_NONE32;
    slot = free_slot();
    if (slot < 0) return MGRT_NONE32;
    t = &g_textures[slot];
    zero = calloc(sw * sh, 4);
    if (zero == NULL) return MGRT_NONE32;
    batch_flush();
    while (glGetError() != GL_NO_ERROR) { }
    glGenTextures(1, &t->id);
    ok = t->id != 0 && upload(t->id, (int)sw, (int)sh, MGRT_TEX_RGBA8, zero);
    free(zero);
    if (ok) {
        glGenFramebuffersOES(1, &t->fbo);
        glGenRenderbuffersOES(1, &t->depth);
        glBindRenderbufferOES(GL_RENDERBUFFER_OES, t->depth);
        glRenderbufferStorageOES(GL_RENDERBUFFER_OES, GL_DEPTH24_STENCIL8_OES, (GLsizei)sw, (GLsizei)sh);
        glBindFramebufferOES(GL_FRAMEBUFFER_OES, t->fbo);
        glFramebufferTexture2DOES(GL_FRAMEBUFFER_OES, GL_COLOR_ATTACHMENT0_OES, GL_TEXTURE_2D, t->id, 0);
        glFramebufferRenderbufferOES(GL_FRAMEBUFFER_OES, GL_DEPTH_ATTACHMENT_OES, GL_RENDERBUFFER_OES, t->depth);
        glFramebufferRenderbufferOES(GL_FRAMEBUFFER_OES, GL_STENCIL_ATTACHMENT_OES, GL_RENDERBUFFER_OES, t->depth);
        ok = glCheckFramebufferStatusOES(GL_FRAMEBUFFER_OES) == GL_FRAMEBUFFER_COMPLETE_OES && glGetError() == GL_NO_ERROR;
        /* back to what was drawn into */
        glBindFramebufferOES(GL_FRAMEBUFFER_OES, g_target != MGRT_NONE32 ? g_textures[g_target].fbo : 0);
    }
    if (!ok) {
        mgrt_plat_log("mgrt: no memory for a render target\n");
        if (t->fbo != 0) glDeleteFramebuffersOES(1, &t->fbo);
        if (t->depth != 0) glDeleteRenderbuffersOES(1, &t->depth);
        if (t->id != 0) glDeleteTextures(1, &t->id);
        memset(t, 0, sizeof(*t));
        return MGRT_NONE32;
    }
    t->width = (uint16_t)sw;
    t->height = (uint16_t)sh;
    t->target = true;
    *stored_w = (uint16_t)sw;
    *stored_h = (uint16_t)sh;
    return (uint32_t)slot;
}

/* Points OpenGL at a target (or the screen) with its size. */
static void draw_into(uint32_t target)
{
    const Texture *t = texture_of(target);
    if (t != NULL && t->target) {
        glBindFramebufferOES(GL_FRAMEBUFFER_OES, t->fbo);
        g_cur_w = t->width;
        g_cur_h = t->height;
        g_target = target;
    } else {
        glBindFramebufferOES(GL_FRAMEBUFFER_OES, 0);
        g_cur_w = g_logical_w;
        g_cur_h = g_screen_h;
        g_target = MGRT_NONE32;
    }
    set_projection_2d();
    g_clip[0] = g_clip[1] = 0; g_clip[2] = g_cur_w; g_clip[3] = g_cur_h;
    set_scissor(0, 0, g_cur_w, g_cur_h);
    g_state = 0xFFFFFFFFu;
}

void mgrt_gfx_set_target(uint32_t target)
{
    if (!g_in_frame) return;
    if (target == g_target) return;
    batch_flush();
    draw_into(target);
}

/* glReadPixels reads the screen only: a target's pixels are read where the library keeps them
 * (A8R8G8B8 rows, as the GPU draws them), once the GPU is through. */
bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height)
{
    const Texture         *t = texture_of(target);
    const texture_object_t *object;
    const xgu_texture_t    *x;
    int                    row, col;
    if (t == NULL || !t->target) return false;
    batch_flush();
    glFinish();
    g_drawn = false;
    object = gliFindTextureObject(t->id, NULL);
    x = object != NULL ? (const xgu_texture_t *)object->texture_2d : NULL;
    if (x == NULL || x->swizzled || x->bytes_per_pixel != 4) return false;
    for (row = 0; row < height && row < t->height; row++) {
        const uint8_t *in = (const uint8_t *)x->data + (size_t)row * x->pitch;
        uint8_t       *out = rgba + (size_t)row * (size_t)width * 4u;
        for (col = 0; col < width && col < t->width; col++, in += 4, out += 4) {
            out[0] = in[2]; out[1] = in[1]; out[2] = in[0]; out[3] = in[3];
        }
    }
    return true;
}

/* --- 3D ---------------------------------------------------------------------------------------- */

typedef struct {
    float   u, v;
    uint8_t rgba[4];
} PassVertex;

static PassVertex *g_pass;
static int         g_pass_cap;

static uint8_t to8(float f)
{
    return (uint8_t)(f <= 0.0f ? 0 : f >= 1.0f ? 255 : (int)(f * 255.0f + 0.5f));
}

static void set_rgba(PassVertex *o, float r, float g, float b, float a)
{
    o->rgba[0] = to8(r); o->rgba[1] = to8(g); o->rgba[2] = to8(b); o->rgba[3] = to8(a);
}

/* Fills the texture coordinates and colours of one pass (0 surface, 1 specular, 2 the second
 * texture, 3 the environment, 4 fog, 5 the environment's specular) and draws the draw's primitives with them. */
static void draw_pass(int pass, int primitive, const MgrtVertex3D *v, int vertex_count, const uint32_t *indices,
                      int count, const MgrtState3D *state, bool env)
{
    int i;
    for (i = 0; i < vertex_count; i++) {
        const MgrtVertex3D *c = &v[i];
        PassVertex         *o = &g_pass[i];
        const float         keep = 1.0f - c->fog;
        switch (pass) {
        case 0:
            o->u = c->u; o->v = c->v;
            if (env && c->env[3] > 0.0f) {   /* the surface under the environment */
                const float k = 1.0f - c->env[3];
                set_rgba(o, c->diffuse[0] * k, c->diffuse[1] * k, c->diffuse[2] * k, c->diffuse[3]);
            } else {
                set_rgba(o, c->diffuse[0], c->diffuse[1], c->diffuse[2], c->diffuse[3]);
            }
            break;
        case 1:
            o->u = c->u; o->v = c->v;
            set_rgba(o, c->specular[0] * c->diffuse[3] * keep, c->specular[1] * c->diffuse[3] * keep,
                     c->specular[2] * c->diffuse[3] * keep, 1.0f);
            break;
        case 2:
            o->u = c->u2; o->v = c->v2;
            memset(o->rgba, 255, 4);
            break;
        case 3: {
            const float a = c->env[3] * c->diffuse[3] * keep;
            mgrt_env_sphere_uv(c->env, &o->u, &o->v);
            set_rgba(o, a, a, a, 1.0f);
            break;
        }
        case 5: {
            const float a = c->diffuse[3] * keep;
            mgrt_env_sphere_uv(c->env, &o->u, &o->v);
            set_rgba(o, state->env_specular[0] * a, state->env_specular[1] * a, state->env_specular[2] * a, 1.0f);
            break;
        }
        default:
            o->u = c->u; o->v = c->v;
            set_rgba(o, state->fog_color[0], state->fog_color[1], state->fog_color[2], c->fog);
            break;
        }
    }
    staging_room((size_t)vertex_count * (sizeof(MgrtVertex3D) + 2u * sizeof(PassVertex)), 3);
    glVertexPointer(4, GL_FLOAT, sizeof(MgrtVertex3D), &v[0].x);
    glTexCoordPointer(2, GL_FLOAT, sizeof(PassVertex), &g_pass[0].u);
    glColorPointer(4, GL_UNSIGNED_BYTE, sizeof(PassVertex), g_pass[0].rgba);
    glDrawElements(primitive == MGRT_PRIM_LINES ? GL_LINES : GL_TRIANGLES, count, GL_UNSIGNED_INT, indices);
}

void mgrt_gfx_draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                      const uint32_t *indices, int count, const MgrtState3D *state)
{
    /* XNA's clip space to OpenGL's: z from 0..w to -w..w */
    static const GLfloat m[16] = { 1, 0, 0, 0,  0, 1, 0, 0,  0, 0, 2, 0,  0, 0, -1, 1 };
    const bool env = state->env_map != MGRT_NONE32 && !state->env_is_cube;
    bool       specular = false, fog = false;
    int        i;

    if (count <= 0 || vertex_count <= 0) return;
    batch_flush();
    g_state = 0xFFFFFFFFu;   /* the quads' state is set again */
    if (vertex_count > g_pass_cap) {
        PassVertex *grown = (PassVertex *)realloc(g_pass, sizeof(PassVertex) * (size_t)vertex_count);
        if (grown == NULL) return;
        g_pass = grown;
        g_pass_cap = vertex_count;
    }
    for (i = 0; i < vertex_count; i++) {
        if (v[i].specular[0] > 0 || v[i].specular[1] > 0 || v[i].specular[2] > 0) specular = true;
        if (v[i].fog > 0) fog = true;
    }

    glMatrixMode(GL_PROJECTION);
    glLoadMatrixf(m);
    glMatrixMode(GL_MODELVIEW);
    set_viewport((int)state->viewport[0], (int)state->viewport[1], (int)state->viewport[2], (int)state->viewport[3]);

    /* surface */
    if (state->depth != MGRT_DEPTH_NONE) {
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
        glDepthMask(state->depth == MGRT_DEPTH_WRITE ? GL_TRUE : GL_FALSE);
    } else {
        glDisable(GL_DEPTH_TEST);
    }
    if (state->alpha_mode != MGRT_ALPHA_TEST_NONE) {
        const float *t = state->alpha_test;
        int          ref = (int)(t[0] * 255.0f + 0.999f);
        if (ref < 0) ref = 0;
        if (ref > 255) ref = 255;
        glEnable(GL_ALPHA_TEST);
        if (state->alpha_mode == MGRT_ALPHA_TEST_LESS)
            glAlphaFunc(t[2] < 0.0f ? GL_GEQUAL : GL_LESS, (float)ref / 255.0f);
        else
            glAlphaFunc(t[2] > 0.0f ? GL_EQUAL : GL_NOTEQUAL, (float)(int)(t[0] * 255.0f + 0.5f) / 255.0f);
    }
    bind_texture(texture, g_linear, g_wrap);
    blend_for(g_blend);
    draw_pass(0, primitive, v, vertex_count, indices, count, state, env);
    glDisable(GL_ALPHA_TEST);

    /* the passes over it: same depth, no depth writes */
    if (specular || fog || env || state->texture2 != MGRT_NONE32) {
        if (state->depth != MGRT_DEPTH_NONE) glDepthFunc(GL_EQUAL);
        glDepthMask(GL_FALSE);
        glEnable(GL_BLEND);
        if (state->texture2 != MGRT_NONE32) {
            bind_texture(state->texture2, state->linear2, state->wrap2);
            glBlendFunc(GL_DST_COLOR, GL_SRC_COLOR);   /* 2 * source * destination */
            draw_pass(2, primitive, v, vertex_count, indices, count, state, env);
        }
        if (specular) {
            bind_texture(MGRT_NONE32, false, false);
            glBlendFunc(GL_ONE, GL_ONE);
            draw_pass(1, primitive, v, vertex_count, indices, count, state, env);
        }
        if (env) {
            bind_texture(state->env_map, true, false);
            glBlendFunc(GL_ONE, GL_ONE);
            draw_pass(3, primitive, v, vertex_count, indices, count, state, env);
            if (state->env_specular[0] > 0.0f || state->env_specular[1] > 0.0f || state->env_specular[2] > 0.0f) {
                /* rgb += specular * e.a: the colour as it is, the alpha the texture's */
                glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_COMBINE);
                glTexEnvi(GL_TEXTURE_ENV, GL_COMBINE_RGB, GL_REPLACE);
                glTexEnvi(GL_TEXTURE_ENV, GL_SRC0_RGB, GL_PRIMARY_COLOR);
                glTexEnvi(GL_TEXTURE_ENV, GL_COMBINE_ALPHA, GL_REPLACE);
                glTexEnvi(GL_TEXTURE_ENV, GL_SRC0_ALPHA, GL_TEXTURE);
                glBlendFunc(GL_SRC_ALPHA, GL_ONE);
                draw_pass(5, primitive, v, vertex_count, indices, count, state, env);
                glTexEnvi(GL_TEXTURE_ENV, GL_SRC0_RGB, GL_TEXTURE);
                glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_MODULATE);
            }
        }
        if (fog) {
            bind_texture(MGRT_NONE32, false, false);
            glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
            draw_pass(4, primitive, v, vertex_count, indices, count, state, env);
        }
    }

    /* back to the quads' state */
    glDepthMask(GL_FALSE);
    glDisable(GL_DEPTH_TEST);
    set_projection_2d();
    g_drawn = true;
}

/* Hardware transform and lighting: not yet (the core shades). */
/* A BasicEffect draw transformed and lit by the NV2A: the game's vertices as they are (the
 * arrays point into them), World, View and Projection as OpenGL's matrices, BasicEffect's
 * lights as OpenGL's (the specular is added after the texture: the library uses the NV2A's
 * separate specular colour).
 *
 * OpenGL ES lights in eye space with the viewer at infinity on +z; BasicEffect's specular uses
 * the direction to the eye. So "eye space" here is the world turned (R) so that the direction
 * from the draw's centre to the eye is +z: modelview World R, projection R^T View Projection
 * (positions unchanged), lights turned by R. Exact at the centre. MGRT_XBOX_NO_DIRECT turns it
 * off for comparisons. */
bool mgrt_gfx_draw_3d_direct(const MgrtDraw3D *d, const MgrtState3D *state)
{
    static const GLenum prims[4] = { GL_TRIANGLES, GL_TRIANGLE_STRIP, GL_LINES, GL_LINE_STRIP };
    const bool lines = d->primitive >= 2, strip = d->primitive == 1 || d->primitive == 3;
    const int  n = strip ? d->primitive_count + (lines ? 1 : 2) : d->primitive_count * (lines ? 2 : 3);
    const bool tex = d->texture >= 0 && d->texture_handle != MGRT_NONE32;
    float      rot[3][3], modelview[16], projection[16];
    int        i, k;

#ifdef MGRT_XBOX_NO_DIRECT
    return false;
#endif
    if (d->primitive < 0 || d->primitive > 3 || d->position < 0 || d->vertex_count <= 0 || n <= 0) return false;
    if (d->indices != NULL) {
        for (i = 0; i < n; i++) {
            const uint32_t v = d->index_size == 2 ? ((const uint16_t *)d->indices)[i] : ((const uint32_t *)d->indices)[i];
            if (v >= (uint32_t)d->vertex_count) return false;
        }
    } else if (n > d->vertex_count) {
        return false;
    }
    if (!d->lighting && d->vertex_color && d->vertex_count > g_pass_cap) {
        PassVertex *grown = (PassVertex *)realloc(g_pass, sizeof(PassVertex) * (size_t)d->vertex_count);
        if (grown == NULL) return false;
        g_pass = grown;
        g_pass_cap = d->vertex_count;
    }
    batch_flush();
    g_state = 0xFFFFFFFFu;   /* the quads' state is set again */

    /* the lighting space */
    {
        const float *w = d->world;
        float        lo[3] = { 0, 0, 0 }, hi[3] = { 0, 0, 0 }, c[3], x[3], y[3], z[3], len, view[16];
        int          a, b;
        if (d->lighting) {
            for (i = 0; i < d->vertex_count; i++) {
                float p[3];
                memcpy(p, d->vertices + (size_t)i * (size_t)d->stride + d->position, sizeof(p));
                for (k = 0; k < 3; k++) {
                    if (i == 0 || p[k] < lo[k]) lo[k] = p[k];
                    if (i == 0 || p[k] > hi[k]) hi[k] = p[k];
                }
            }
        }
        for (k = 0; k < 3; k++) {
            const float m[3] = { (lo[0] + hi[0]) * 0.5f, (lo[1] + hi[1]) * 0.5f, (lo[2] + hi[2]) * 0.5f };
            c[k] = m[0] * w[k] + m[1] * w[4 + k] + m[2] * w[8 + k] + w[12 + k];
        }
        for (k = 0; k < 3; k++) z[k] = d->eye[k] - c[k];
        len = sqrtf(z[0] * z[0] + z[1] * z[1] + z[2] * z[2]);
        if (d->lighting && len > 1e-6f) { z[0] /= len; z[1] /= len; z[2] /= len; } else { z[0] = 0; z[1] = 0; z[2] = 1; }
        /* x = up cross z, with an up not along z */
        if (fabsf(z[1]) < 0.9f) { x[0] = z[2]; x[1] = 0; x[2] = -z[0]; }
        else                    { x[0] = 0; x[1] = -z[2]; x[2] = z[1]; }
        len = sqrtf(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]);
        x[0] /= len; x[1] /= len; x[2] /= len;
        y[0] = z[1] * x[2] - z[2] * x[1];
        y[1] = z[2] * x[0] - z[0] * x[2];
        y[2] = z[0] * x[1] - z[1] * x[0];
        for (k = 0; k < 3; k++) { rot[k][0] = x[k]; rot[k][1] = y[k]; rot[k][2] = z[k]; }
        /* World R (XNA's rows in memory are OpenGL's columns: the same sixteen floats) */
        for (a = 0; a < 4; a++) {
            for (b = 0; b < 3; b++) modelview[a * 4 + b] = w[a * 4] * rot[0][b] + w[a * 4 + 1] * rot[1][b] + w[a * 4 + 2] * rot[2][b];
            modelview[a * 4 + 3] = w[a * 4 + 3];
        }
        /* R^T View, then times Projection; z from XNA's 0..w to OpenGL's -w..w */
        for (a = 0; a < 3; a++)
            for (b = 0; b < 4; b++) view[a * 4 + b] = rot[0][a] * d->view[b] + rot[1][a] * d->view[4 + b] + rot[2][a] * d->view[8 + b];
        for (b = 0; b < 4; b++) view[12 + b] = d->view[12 + b];
        for (a = 0; a < 4; a++) {
            for (b = 0; b < 4; b++) {
                float sum = 0.0f;
                for (k = 0; k < 4; k++) sum += view[a * 4 + k] * d->projection[k * 4 + b];
                projection[a * 4 + b] = sum;
            }
            projection[a * 4 + 2] = 2.0f * projection[a * 4 + 2] - projection[a * 4 + 3];
        }
    }
    glMatrixMode(GL_PROJECTION);
    glLoadMatrixf(projection);
    glMatrixMode(GL_MODELVIEW);
    set_viewport((int)state->viewport[0], (int)state->viewport[1], (int)state->viewport[2], (int)state->viewport[3]);

    /* lights and colours */
    if (d->lighting) {
        static const GLfloat black[4] = { 0, 0, 0, 1 };
        const GLfloat diffuse[4] = { d->diffuse[0], d->diffuse[1], d->diffuse[2], d->diffuse[3] };
        const GLfloat emissive[4] = { d->emissive[0], d->emissive[1], d->emissive[2], 0.0f };
        const GLfloat specular[4] = { d->specular[0], d->specular[1], d->specular[2], 0.0f };
        glLoadIdentity();   /* the lights' directions are in the lighting space already */
        glEnable(GL_LIGHTING);
        glEnable(GL_NORMALIZE);
        glLightModelfv(GL_LIGHT_MODEL_AMBIENT, black);   /* the ambient term is in the emissive colour */
        glMaterialfv(GL_FRONT_AND_BACK, GL_AMBIENT, black);
        glMaterialfv(GL_FRONT_AND_BACK, GL_DIFFUSE, diffuse);
        glMaterialfv(GL_FRONT_AND_BACK, GL_EMISSION, emissive);
        glMaterialfv(GL_FRONT_AND_BACK, GL_SPECULAR, specular);
        glMaterialf(GL_FRONT_AND_BACK, GL_SHININESS, d->specular_power > 128.0f ? 128.0f : d->specular_power);
        for (k = 0; k < 3; k++) {
            const float *ld = d->light_diffuse[k], *ls = d->light_specular[k], *dir = d->light_dir[k];
            const float  len = sqrtf(dir[0] * dir[0] + dir[1] * dir[1] + dir[2] * dir[2]);
            GLfloat      to_light[4], colour[4];
            if ((ld[0] == 0 && ld[1] == 0 && ld[2] == 0 && ls[0] == 0 && ls[1] == 0 && ls[2] == 0) || len <= 0.0f) {
                glDisable(GL_LIGHT0 + k);
                continue;
            }
            /* toward the light, turned into the lighting space: (L . x, L . y, L . z) */
            to_light[0] = -(dir[0] * rot[0][0] + dir[1] * rot[1][0] + dir[2] * rot[2][0]) / len;
            to_light[1] = -(dir[0] * rot[0][1] + dir[1] * rot[1][1] + dir[2] * rot[2][1]) / len;
            to_light[2] = -(dir[0] * rot[0][2] + dir[1] * rot[1][2] + dir[2] * rot[2][2]) / len;
            to_light[3] = 0.0f;
            glLightfv(GL_LIGHT0 + k, GL_POSITION, to_light);
            glLightfv(GL_LIGHT0 + k, GL_AMBIENT, black);
            colour[0] = ld[0]; colour[1] = ld[1]; colour[2] = ld[2]; colour[3] = 1.0f;
            glLightfv(GL_LIGHT0 + k, GL_DIFFUSE, colour);
            colour[0] = ls[0]; colour[1] = ls[1]; colour[2] = ls[2];
            glLightfv(GL_LIGHT0 + k, GL_SPECULAR, colour);
            glEnable(GL_LIGHT0 + k);
        }
        glEnableClientState(GL_NORMAL_ARRAY);
        glNormalPointer(GL_FLOAT, d->stride, d->vertices + d->normal);
        glDisableClientState(GL_COLOR_ARRAY);
    } else if (d->vertex_color) {
        for (i = 0; i < d->vertex_count; i++) {
            const uint8_t *c = d->vertices + (size_t)i * (size_t)d->stride + d->color;   /* XNA Color: r, g, b, a */
            set_rgba(&g_pass[i], d->diffuse[0] * (float)c[0] / 255.0f, d->diffuse[1] * (float)c[1] / 255.0f,
                     d->diffuse[2] * (float)c[2] / 255.0f, d->diffuse[3] * (float)c[3] / 255.0f);
        }
        glColorPointer(4, GL_UNSIGNED_BYTE, sizeof(PassVertex), g_pass[0].rgba);
    } else {
        glDisableClientState(GL_COLOR_ARRAY);
        glColor4f(d->diffuse[0], d->diffuse[1], d->diffuse[2], d->diffuse[3]);
    }
    glLoadMatrixf(modelview);

    /* culling: XNA culls by the winding on the screen */
    if (d->cull != 0 && !lines) {
        glEnable(GL_CULL_FACE);
        glCullFace(GL_BACK);
        glFrontFace(d->cull == 2 ? GL_CW : GL_CCW);
    }
    if (state->depth != MGRT_DEPTH_NONE) {
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
        glDepthMask(state->depth == MGRT_DEPTH_WRITE ? GL_TRUE : GL_FALSE);
    } else {
        glDisable(GL_DEPTH_TEST);
    }
    if (state->alpha_mode != MGRT_ALPHA_TEST_NONE) {
        const float *t = state->alpha_test;
        int          ref = (int)(t[0] * 255.0f + 0.999f);
        if (ref < 0) ref = 0;
        if (ref > 255) ref = 255;
        glEnable(GL_ALPHA_TEST);
        if (state->alpha_mode == MGRT_ALPHA_TEST_LESS)
            glAlphaFunc(t[2] < 0.0f ? GL_GEQUAL : GL_LESS, (float)ref / 255.0f);
        else
            glAlphaFunc(t[2] > 0.0f ? GL_EQUAL : GL_NOTEQUAL, (float)(int)(t[0] * 255.0f + 0.5f) / 255.0f);
    }
    if (tex) {
        bind_texture(d->texture_handle, g_linear, g_wrap);
        glTexCoordPointer(2, GL_FLOAT, d->stride, d->vertices + d->texture);
        glMatrixMode(GL_TEXTURE);
        glLoadIdentity();
        glScalef(d->us, d->vs, 1.0f);
        glMatrixMode(GL_MODELVIEW);
    } else {
        bind_texture(MGRT_NONE32, false, false);
    }
    blend_for(g_blend);
    staging_room((size_t)d->vertex_count * (3u * (size_t)d->stride + sizeof(PassVertex)), 4);
    glVertexPointer(3, GL_FLOAT, d->stride, d->vertices + d->position);
    if (d->indices != NULL)
        glDrawElements(prims[d->primitive], n, d->index_size == 2 ? GL_UNSIGNED_SHORT : GL_UNSIGNED_INT, d->indices);
    else
        glDrawArrays(prims[d->primitive], 0, n);

    /* back to the quads' state */
    if (tex) {
        glMatrixMode(GL_TEXTURE);
        glLoadIdentity();
        glMatrixMode(GL_MODELVIEW);
    }
    glLoadIdentity();
    if (d->lighting) {
        glDisable(GL_LIGHTING);
        glDisable(GL_NORMALIZE);
        glDisableClientState(GL_NORMAL_ARRAY);
    }
    glEnableClientState(GL_COLOR_ARRAY);
    glColor4f(1.0f, 1.0f, 1.0f, 1.0f);
    glDisable(GL_CULL_FACE);
    glDisable(GL_ALPHA_TEST);
    glDepthMask(GL_FALSE);
    glDisable(GL_DEPTH_TEST);
    set_projection_2d();
    g_drawn = true;
    return true;
}
