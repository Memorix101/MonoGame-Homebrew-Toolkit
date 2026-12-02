/* PSP graphics on the GU library of the PSP SDK (adapted from the Godot Retro Runtime's
 * psp_gu.c). The screen is 480 x 272; the core's scaling layer fits the game's back buffer
 * into it, and quads arrive in screen pixels.
 *
 * Quads are batched: the vertices go into blocks taken from the display list, and a batch
 * is drawn when the state changes. Textures are RGBA8 (GU_PSM_8888) or, baked with
 * PSP_TEXTURES=16, the GU's 16-bit formats (5650, 5551, 4444), powers of two from 8 to
 * 512 (the baker's rule), swizzled into 16-byte x 8-row blocks, which the GU reads fastest;
 * in video memory while it has room, else in main memory.
 *
 * The GU reads vertices and textures from memory by itself, not through the CPU's cache:
 * what the CPU wrote is written back before it is drawn. The display list is written
 * uncached by the SDK. MGRT_PROFILE: the profile's text at the top of the screen. */
#include <malloc.h>
#include <math.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>

#include <pspdisplay.h>
#include <pspge.h>
#include <pspgu.h>
#include <pspkernel.h>
#include <vram.h>

#include "../../core/mgrt_core.h"
#include "../../core/mgrt_platform.h"
#include "psp_gfx.h"

#define SCREEN_W 480
#define SCREEN_H 272
#define BUFFER_W 512 /* a row of the frame buffer in video memory */

#define MAX_TEXTURES 256
#define LIST_BYTES   (1024u * 1024u)
#define BLOCK_VERTS  1020u

typedef struct {
    float    u, v;
    uint32_t abgr;
    float    x, y, z;
} Vertex;

#define VERTEX_FORMAT (GU_TEXTURE_32BITF | GU_COLOR_8888 | GU_VERTEX_32BITF)

typedef struct {
    void    *pixels;   /* NULL: free slot */
    uint16_t width, height;
    bool     in_vram;
    bool     target;     /* a render target: in video memory, not swizzled */
    uint8_t  psm;        /* GU_PSM_8888, 5650, 5551 or 4444 */
} Texture;

static uint32_t g_list[LIST_BYTES / 4] __attribute__((aligned(16)));
static Texture  g_textures[MAX_TEXTURES];

static Vertex  *g_block;
static uint32_t g_block_used, g_block_size, g_batch_first;

static int      g_blend = MGRT_BLEND_ALPHA;
static bool     g_linear = true, g_wrap;
static uint32_t g_state = 0xFFFFFFFFu;   /* texture + 1, blend, filter, wrap (see apply_state) */
static bool     g_in_frame;
static void    *g_draw_buf;                  /* the screen's buffer being drawn (relative to VRAM) */
static uint32_t g_target = MGRT_NONE32;      /* what is drawn into: a target, or the screen */
static int      g_cur_w = SCREEN_W, g_cur_h = SCREEN_H;
static int      g_scissor[4] = { 0, 0, SCREEN_W, SCREEN_H };   /* x, y, w, h: the clip rectangle */

static void set_scissor(int x, int y, int w, int h)
{
    g_scissor[0] = x; g_scissor[1] = y; g_scissor[2] = w; g_scissor[3] = h;
    sceGuScissor(x, y, w, h);
}

static void batch_flush(void);

/* Pixels a draw of the frame being built may still read: freed when the frame is done. */
#define MAX_RETIRED 64
static struct { void *pixels; bool in_vram; } g_retired[MAX_RETIRED];
static int g_retired_count;

static void free_pixels(void *pixels, bool in_vram)
{
    if (in_vram) vfree(pixels);
    else free(pixels);
}

static void retire(void *pixels, bool in_vram)
{
    if (!g_in_frame) { free_pixels(pixels, in_vram); return; }
    if (g_retired_count == MAX_RETIRED) {   /* full: wait for what was drawn so far */
        batch_flush();
        mgrt_plat_log("mgrt: many texture changes in one frame\n");
    }
    if (g_retired_count < MAX_RETIRED) {
        g_retired[g_retired_count].pixels = pixels;
        g_retired[g_retired_count].in_vram = in_vram;
        g_retired_count++;
    }
}


bool psp_gfx_init(void)
{
    /* Two frame buffers and the depth buffer take 1.4 MB of the 2 MB of video memory;
     * textures get what is left and go into main memory after that. */
    void *front = vrelptr(vramalloc(BUFFER_W * SCREEN_H * 4));
    void *back = vrelptr(vramalloc(BUFFER_W * SCREEN_H * 4));
    void *depth = vrelptr(vramalloc(BUFFER_W * SCREEN_H * 2));

    sceGuInit();
    sceGuStart(GU_DIRECT, g_list);
    sceGuDrawBuffer(GU_PSM_8888, front, BUFFER_W);
    g_draw_buf = front;
    sceGuDispBuffer(SCREEN_W, SCREEN_H, back, BUFFER_W);
    sceGuDepthBuffer(depth, BUFFER_W);
    sceGuOffset(2048 - SCREEN_W / 2, 2048 - SCREEN_H / 2);
    sceGuViewport(2048, 2048, SCREEN_W, SCREEN_H);
    sceGuDepthRange(65535, 0);
    sceGuScissor(0, 0, SCREEN_W, SCREEN_H);
    sceGuEnable(GU_SCISSOR_TEST);
    sceGuShadeModel(GU_SMOOTH);
    sceGuTexFunc(GU_TFX_MODULATE, GU_TCC_RGBA);   /* texture times vertex colour */
    sceGuTexScale(1.0f, 1.0f);
    sceGuTexOffset(0.0f, 0.0f);
    sceGuDisable(GU_DEPTH_TEST);
    sceGuDisable(GU_CULL_FACE);
    sceGuFinish();
    sceGuSync(GU_SYNC_FINISH, GU_SYNC_WHAT_DONE);
    sceDisplayWaitVblankStart();
    sceGuDisplay(GU_TRUE);
    return true;
}

void psp_gfx_shutdown(void)
{
    sceGuDisplay(GU_FALSE);
    sceGuTerm();
}

void mgrt_gfx_screen_size(int *width, int *height)
{
    *width = SCREEN_W;
    *height = SCREEN_H;
}

/* --- batches ------------------------------------------------------------------------------ */

static void batch_flush(void)
{
    if (g_block_used > g_batch_first)
        sceGuDrawArray(GU_TRIANGLES, VERTEX_FORMAT | GU_TRANSFORM_2D, (int)(g_block_used - g_batch_first), NULL,
                       &g_block[g_batch_first]);
    g_batch_first = g_block_used;
}

static Vertex *batch_reserve(uint32_t count)
{
    Vertex *out;
    if (g_block_used + count > g_block_size) {
        batch_flush();
        g_block = (Vertex *)sceGuGetMemory((int)(BLOCK_VERTS * sizeof(Vertex)));
        g_block_size = g_block != NULL ? BLOCK_VERTS : 0;
        g_block_used = g_batch_first = 0;
        if (g_block == NULL) return NULL;
    }
    out = &g_block[g_block_used];
    g_block_used += count;
    return out;
}

/* --- state ----------------------------------------------------------------------------------- */

void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap)
{
    g_blend = blend;
    g_linear = linear_filter;
    g_wrap = wrap;
}

static void apply_state(uint32_t texture)
{
    const Texture *t = texture < MAX_TEXTURES && g_textures[texture].pixels != NULL ? &g_textures[texture] : NULL;
    const uint32_t state = (t != NULL ? texture + 1u : 0u) | ((uint32_t)g_blend << 16) | (g_linear ? 1u << 20 : 0u) |
                           (g_wrap ? 1u << 21 : 0u);
    if (state == g_state) return;
    batch_flush();
    if (t != NULL) {
        sceGuEnable(GU_TEXTURE_2D);
        sceGuTexMode(t->psm, 0, 0, t->target ? GU_FALSE : GU_TRUE);
        sceGuTexImage(0, t->width, t->height, t->width, t->pixels);
        sceGuTexFilter(g_linear ? GU_LINEAR : GU_NEAREST, g_linear ? GU_LINEAR : GU_NEAREST);
        sceGuTexWrap(g_wrap ? GU_REPEAT : GU_CLAMP, g_wrap ? GU_REPEAT : GU_CLAMP);
    } else {
        sceGuDisable(GU_TEXTURE_2D);
    }
    switch (g_blend) {
    case MGRT_BLEND_OPAQUE:
        sceGuDisable(GU_BLEND);
        break;
    case MGRT_BLEND_ADDITIVE:
        sceGuEnable(GU_BLEND);
        sceGuBlendFunc(GU_ADD, GU_SRC_ALPHA, GU_FIX, 0, 0xFFFFFFFF);
        break;
    case MGRT_BLEND_NONPREMULTIPLIED:
        sceGuEnable(GU_BLEND);
        sceGuBlendFunc(GU_ADD, GU_SRC_ALPHA, GU_ONE_MINUS_SRC_ALPHA, 0, 0);
        break;
    default:   /* premultiplied alpha: One, InverseSourceAlpha */
        sceGuEnable(GU_BLEND);
        sceGuBlendFunc(GU_ADD, GU_FIX, GU_ONE_MINUS_SRC_ALPHA, 0xFFFFFFFF, 0);
        break;
    }
    g_state = state;
}

void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1)
{
    batch_flush();
    if (x0 < 0) x0 = 0;
    if (y0 < 0) y0 = 0;
    if (x1 > g_cur_w) x1 = g_cur_w;
    if (y1 > g_cur_h) y1 = g_cur_h;
    if (x1 <= x0 || y1 <= y0) { x0 = y0 = 0; x1 = y1 = 1; }   /* nothing: a pixel the size of nothing */
    set_scissor(x0, y0, x1 - x0, y1 - y0);
}

/* --- frames ----------------------------------------------------------------------------- */

static uint32_t to_abgr(uint32_t rgba)
{
    return (rgba >> 24) | ((rgba >> 8) & 0xFF00u) | ((rgba << 8) & 0xFF0000u) | (rgba << 24);
}

static void draw_into(uint32_t target);

void mgrt_gfx_begin_frame(uint32_t clear_rgba)
{
    sceGuStart(GU_DIRECT, g_list);
    g_in_frame = true;
    draw_into(MGRT_NONE32);
    g_block = NULL;
    g_block_used = g_block_size = g_batch_first = 0;
    g_state = 0xFFFFFFFFu;
    sceGuScissor(0, 0, SCREEN_W, SCREEN_H);
    {
        /* the game's clear colour over its back buffer, black around it */
        int x0, y0, x1, y1;
        mgrt_core_screen_rect(&x0, &y0, &x1, &y1);
        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (x1 > SCREEN_W) x1 = SCREEN_W;
        if (y1 > SCREEN_H) y1 = SCREEN_H;
        const bool bars = x0 > 0 || y0 > 0 || x1 < SCREEN_W || y1 < SCREEN_H;
        sceGuClearColor(bars ? 0xFF000000u : to_abgr(clear_rgba | 0xFFu));
        sceGuClearDepth(0);
        sceGuClear(GU_COLOR_BUFFER_BIT | GU_DEPTH_BUFFER_BIT);
        if (bars) mgrt_gfx_clear(clear_rgba | 0xFFu, x0, y0, x1, y1);
    }
}

/* Clears a rectangle: what sceGuClear does (sprites in the GU's clear mode, in strips 64
 * pixels wide), but only over the rectangle instead of relying on the scissor. The vertices'
 * colour is the clear colour, its alpha the stencil (the alpha of an 8888 buffer). */
void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1)
{
    typedef struct { uint32_t abgr; uint16_t x, y, z, pad; } ClearVertex;
    const uint32_t abgr = to_abgr(rgba);
    const int      strips = (x1 - x0 + 63) / 64;
    ClearVertex   *v;
    int            i;
    batch_flush();
    if (x1 <= x0 || y1 <= y0) return;
    v = (ClearVertex *)sceGuGetMemory((int)(strips * 2 * sizeof(ClearVertex)));
    if (v == NULL) return;
    for (i = 0; i < strips; i++) {
        const int sx = x0 + i * 64, ex = sx + 64 < x1 ? sx + 64 : x1;
        v[i * 2] = (ClearVertex){ abgr, (uint16_t)sx, (uint16_t)y0, 0, 0 };
        v[i * 2 + 1] = (ClearVertex){ abgr, (uint16_t)ex, (uint16_t)y1, 0, 0 };
    }
    /* Clear ignores the clip rectangle (as MonoGame's) */
    sceGuScissor(x0, y0, x1 - x0, y1 - y0);
    sceGuSendCommandi(211, ((GU_COLOR_BUFFER_BIT | GU_STENCIL_BUFFER_BIT | GU_DEPTH_BUFFER_BIT) << 8) | 1);
    sceGuDrawArray(GU_SPRITES, GU_COLOR_8888 | GU_VERTEX_16BIT | GU_TRANSFORM_2D, strips * 2, NULL, v);
    sceGuSendCommandi(211, 0);
    sceGuScissor(g_scissor[0], g_scissor[1], g_scissor[2], g_scissor[3]);
}

/* The profile's text: drawn into a 512 x 32 RGBA texture with the 8 x 8 font of the SDK's
 * debug screen (four lines of 60 characters) and drawn over each frame by the GU. */
extern unsigned char msx[];   /* libpspdebug: 8 bytes per character, top row first */

#define OVERLAY_W 512
#define OVERLAY_H 32
static uint32_t *g_overlay;   /* NULL: no text */

static void draw_overlay(void)
{
    struct { uint16_t u, v; uint16_t x, y, z; } *v;
    if (g_overlay == NULL) return;
    batch_flush();
    v = sceGuGetMemory(2 * sizeof(*v));
    if (v == NULL) return;
    v[0].u = 0; v[0].v = 0; v[0].x = 0; v[0].y = 0; v[0].z = 0;
    v[1].u = SCREEN_W; v[1].v = OVERLAY_H; v[1].x = SCREEN_W; v[1].y = OVERLAY_H; v[1].z = 0;   /* 1:1 */
    set_scissor(0, 0, SCREEN_W, SCREEN_H);
    sceGuEnable(GU_TEXTURE_2D);
    sceGuTexMode(GU_PSM_8888, 0, 0, GU_FALSE);
    sceGuTexImage(0, OVERLAY_W, OVERLAY_H, OVERLAY_W, g_overlay);
    sceGuTexFilter(GU_NEAREST, GU_NEAREST);
    sceGuTexWrap(GU_CLAMP, GU_CLAMP);
    sceGuEnable(GU_BLEND);
    sceGuBlendFunc(GU_ADD, GU_SRC_ALPHA, GU_ONE_MINUS_SRC_ALPHA, 0, 0);
    sceGuColor(0xFFFFFFFFu);
    sceGuDrawArray(GU_SPRITES, GU_TEXTURE_16BIT | GU_VERTEX_16BIT | GU_TRANSFORM_2D, 2, NULL, v);
    g_state = 0xFFFFFFFFu;
}

void mgrt_gfx_end_frame(void)
{
    uint64_t t0 = 0;
    if (!g_in_frame) return;
    if (g_target != MGRT_NONE32) draw_into(MGRT_NONE32);
    batch_flush();
    draw_overlay();
    sceGuFinish();
    if (g_mgrt_profile) t0 = mgrt_plat_time_us();
    sceGuSync(GU_SYNC_FINISH, GU_SYNC_WHAT_DONE);
    sceDisplayWaitVblankStart();
    if (g_mgrt_profile) mgrt_profile_add(MGRT_PROF_WAIT, mgrt_plat_time_us() - t0);
    g_draw_buf = sceGuSwapBuffers();
    g_in_frame = false;
    while (g_retired_count > 0) {
        g_retired_count--;
        free_pixels(g_retired[g_retired_count].pixels, g_retired[g_retired_count].in_vram);
    }
}

/* The profile's text (MGRT_PROFILE), drawn at the top of every frame until the next. The
 * texture is new memory each time: the GU may still read the old one (freed after the frame). */
void mgrt_gfx_overlay(const char *text)
{
    uint32_t *px;
    int       i, n = text != NULL ? (int)strlen(text) : 0;
    if (g_overlay != NULL) retire(g_overlay, false);
    g_overlay = NULL;
    if (n == 0) return;
    px = (uint32_t *)memalign(16, OVERLAY_W * OVERLAY_H * 4);
    if (px == NULL) return;
    for (i = 0; i < OVERLAY_W * OVERLAY_H; i++) px[i] = 0x80000000u;   /* half transparent black */
    for (i = 0; i < n && i < 4 * 60; i++) {
        const unsigned char *glyph = &msx[(unsigned char)text[i] * 8];
        const int            cx = (i % 60) * 8, cy = (i / 60) * 8;
        int                  row, col;
        for (row = 0; row < 8; row++)
            for (col = 0; col < 8; col++)
                if (glyph[row] & (0x80 >> col)) px[(cy + row) * OVERLAY_W + cx + col] = 0xFFFFFFFFu;
    }
    sceKernelDcacheWritebackRange(px, OVERLAY_W * OVERLAY_H * 4);
    g_overlay = px;
}

/* One quad in screen pixels, as two triangles (top left, top right, bottom right, bottom left). */
void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba)
{
    static const int order[6] = { 0, 1, 3, 1, 2, 3 };
    const uint32_t   abgr = to_abgr(rgba);
    float            w = 1.0f, h = 1.0f;
    Vertex          *out;
    int              i;

    apply_state(texture);
    out = batch_reserve(6);
    if (out == NULL) return;
    /* untransformed vertices have their texture coordinates in texels */
    if (texture < MAX_TEXTURES && g_textures[texture].pixels != NULL) {
        w = (float)g_textures[texture].width;
        h = (float)g_textures[texture].height;
    }
    for (i = 0; i < 6; i++) {
        const int c = order[i];
        out[i].u = uv[c * 2] * w;
        out[i].v = uv[c * 2 + 1] * h;
        out[i].abgr = abgr;
        out[i].x = xy[c * 2];
        out[i].y = xy[c * 2 + 1];
        out[i].z = 0.0f;
    }
}

/* --- textures ----------------------------------------------------------------------------- */

void mgrt_gfx_texture_caps(MgrtTextureCaps *caps)
{
    caps->rgba8 = true;
    caps->pow2 = true;
    caps->min_size = 8;
    caps->max_size = 512;
    caps->cube_maps = false;
}

/* 16-byte x 8-row blocks, one after the other (what the GU reads fastest). */
static void swizzle(uint8_t *out, const uint8_t *in, uint32_t row_bytes, uint32_t height)
{
    const uint32_t blocks_x = row_bytes / 16, blocks_y = height / 8;
    uint32_t      *to = (uint32_t *)(void *)out;
    uint32_t       bx, by, row;
    for (by = 0; by < blocks_y; by++)
        for (bx = 0; bx < blocks_x; bx++) {
            const uint32_t *from = (const uint32_t *)(const void *)(in + by * 8 * row_bytes + bx * 16);
            for (row = 0; row < 8; row++) {
                *to++ = from[0]; *to++ = from[1]; *to++ = from[2]; *to++ = from[3];
                from += row_bytes / 4;
            }
        }
}

/* The GU's format of an asset's, and its bytes per pixel; -1: not one the GU takes. */
static int psm_of(int format, uint32_t *bpp)
{
    *bpp = 2;
    switch (format) {
    case MGRT_TEX_RGBA8:    *bpp = 4; return GU_PSM_8888;
    case MGRT_TEX_RGB565:   return GU_PSM_5650;
    case MGRT_TEX_ARGB1555: return GU_PSM_5551;
    case MGRT_TEX_ARGB4444: return GU_PSM_4444;
    default:                return -1;
    }
}

static bool usable(const MgrtTextureAsset *a)
{
    const uint32_t w = a->stored_width, h = a->stored_height;
    uint32_t       bpp;
    return psm_of(a->format, &bpp) >= 0 && w >= 8 && h >= 8 && w <= 512 && h <= 512 &&
           (w & (w - 1)) == 0 && (h & (h - 1)) == 0 && (a->stored_rows == 0 || a->stored_rows == h);
}

/* The 16-bit formats have red in the high bits (as the Dreamcast's, and as the core decodes
 * them); the GU's have it in the low bits. */
static void swap_red_blue(uint16_t *p, uint32_t n, int format)
{
    uint32_t i;
    switch (format) {
    case MGRT_TEX_RGB565:
        for (i = 0; i < n; i++) p[i] = (uint16_t)((p[i] >> 11) | (p[i] & 0x07E0u) | ((p[i] & 31u) << 11));
        break;
    case MGRT_TEX_ARGB1555:
        for (i = 0; i < n; i++) p[i] = (uint16_t)((p[i] & 0x83E0u) | ((p[i] >> 10) & 31u) | ((p[i] & 31u) << 10));
        break;
    default:
        for (i = 0; i < n; i++) p[i] = (uint16_t)((p[i] & 0xF0F0u) | ((p[i] >> 8) & 15u) | ((p[i] & 15u) << 8));
        break;
    }
}

/* Swizzled pixels of an asset in new memory (video memory while it has room). */
static void *upload(const MgrtTextureAsset *a, bool *in_vram, uint8_t *psm)
{
    uint32_t       bpp;
    const int      format = psm_of(a->format, &bpp);
    const uint32_t size = (uint32_t)a->stored_width * a->stored_height * bpp;
    void          *pixels = vramalloc(size);
    *in_vram = pixels != NULL;
    if (pixels == NULL) pixels = memalign(16, size);
    if (pixels == NULL) return NULL;
    swizzle((uint8_t *)pixels, (const uint8_t *)(a + 1), a->stored_width * bpp, a->stored_height);
    if (bpp == 2) swap_red_blue((uint16_t *)pixels, size / 2u, a->format);
    sceKernelDcacheWritebackRange(pixels, size);
    *psm = (uint8_t)format;
    return pixels;
}

uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture)
{
    uint32_t i;
    if (!usable(texture)) return MGRT_NONE32;
    for (i = 0; i < MAX_TEXTURES; i++) {
        Texture *t = &g_textures[i];
        if (t->pixels != NULL) continue;
        t->pixels = upload(texture, &t->in_vram, &t->psm);
        if (t->pixels == NULL) {
            mgrt_plat_log("mgrt: no memory for a texture\n");
            return MGRT_NONE32;
        }
        t->width = texture->stored_width;
        t->height = texture->stored_height;
        t->target = false;
        return i;
    }
    mgrt_plat_log("mgrt: more than 256 textures\n");
    return MGRT_NONE32;
}

/* SetData: within a frame the GU may not have read the old pixels yet (and the list cannot be
 * waited for before it is finished), so the new ones go into new memory (their format may
 * differ from the old: a 16-bit asset changed by the game arrives as RGBA8). */
bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture)
{
    Texture *t = handle < MAX_TEXTURES ? &g_textures[handle] : NULL;
    void    *pixels;
    bool     in_vram;
    uint8_t  psm;
    if (t == NULL || t->pixels == NULL || t->target || !usable(texture) || t->width != texture->stored_width || t->height != texture->stored_height)
        return false;
    pixels = upload(texture, &in_vram, &psm);
    if (pixels == NULL) return false;
    retire(t->pixels, t->in_vram);
    t->pixels = pixels;
    t->in_vram = in_vram;
    t->psm = psm;
    g_state = 0xFFFFFFFFu;
    return true;
}

void mgrt_gfx_texture_unload(uint32_t handle)
{
    if (handle < MAX_TEXTURES && g_textures[handle].pixels != NULL) {
        if (handle == g_target) mgrt_gfx_set_target(MGRT_NONE32);
        retire(g_textures[handle].pixels, g_textures[handle].in_vram);
        g_textures[handle].pixels = NULL;
        g_textures[handle].target = false;
    }
}

/* --- render targets ------------------------------------------------------------------------ */

/* A target is a texture in video memory the GU draws into (unswizzled: a frame buffer's
 * layout), at least 64 pixels wide (a frame buffer's row is a multiple of 64). It uses the
 * screen's depth buffer, so a target taller than the screen draws without depth. The alpha
 * of its pixels is the GU's stencil channel: Clear sets it, and every pixel drawn makes it
 * 255 (MonoGame would blend it: a translucent sprite on a transparent target stays partly
 * transparent there). */

static uint32_t next_pow2(uint32_t v, uint32_t min)
{
    uint32_t p = min;
    while (p < v) p <<= 1;
    return p;
}

uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h)
{
    const uint32_t sw = next_pow2((uint32_t)width, 64), sh = next_pow2((uint32_t)height, 8);
    uint32_t       i;
    if (width <= 0 || height <= 0 || sw > 512 || sh > 512) return MGRT_NONE32;
    for (i = 0; i < MAX_TEXTURES; i++) {
        Texture *t = &g_textures[i];
        if (t->pixels != NULL) continue;
        t->pixels = vramalloc(sw * sh * 4u);
        if (t->pixels == NULL) {
            mgrt_plat_log("mgrt: no video memory for a render target\n");
            return MGRT_NONE32;
        }
        memset((void *)((uintptr_t)t->pixels | 0x40000000u), 0, sw * sh * 4u);   /* uncached */
        t->width = (uint16_t)sw;
        t->height = (uint16_t)sh;
        t->in_vram = true;
        t->target = true;
        t->psm = GU_PSM_8888;
        *stored_w = (uint16_t)sw;
        *stored_h = (uint16_t)sh;
        return i;
    }
    mgrt_plat_log("mgrt: more than 256 textures\n");
    return MGRT_NONE32;
}

/* Points the GU at a target (or the screen's buffer) with its size. */
static void draw_into(uint32_t target)
{
    const Texture *t = target < MAX_TEXTURES && g_textures[target].target ? &g_textures[target] : NULL;
    if (t != NULL) {
        sceGuDrawBufferList(GU_PSM_8888, vrelptr(t->pixels), t->width);
        g_cur_w = t->width;
        g_cur_h = t->height;
        g_target = target;
    } else {
        sceGuDrawBufferList(GU_PSM_8888, g_draw_buf, BUFFER_W);
        g_cur_w = SCREEN_W;
        g_cur_h = SCREEN_H;
        g_target = MGRT_NONE32;
    }
    /* a target's alpha (the stencil channel) becomes opaque where something is drawn: the
     * screen's does not matter */
    if (t != NULL) {
        sceGuEnable(GU_STENCIL_TEST);
        sceGuStencilFunc(GU_ALWAYS, 0xFF, 0xFF);
        sceGuStencilOp(GU_KEEP, GU_KEEP, GU_REPLACE);
    } else {
        sceGuDisable(GU_STENCIL_TEST);
    }
    sceGuOffset(2048 - g_cur_w / 2, 2048 - g_cur_h / 2);
    sceGuViewport(2048, 2048, g_cur_w, g_cur_h);
    set_scissor(0, 0, g_cur_w, g_cur_h);
    g_state = 0xFFFFFFFFu;
}

void mgrt_gfx_set_target(uint32_t target)
{
    if (!g_in_frame) return;
    if (target == g_target) return;
    batch_flush();
    draw_into(target);
    sceGuTexFlush();   /* what was drawn may be read as a texture next */
}

bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height)
{
    const Texture *t;
    int            y;
    if (target >= MAX_TEXTURES || !g_textures[target].target) return false;
    t = &g_textures[target];
    if (g_in_frame) {   /* wait for what was drawn so far, then go on with a new list */
        batch_flush();
        sceGuFinish();
        sceGuSync(GU_SYNC_FINISH, GU_SYNC_WHAT_DONE);
        sceGuStart(GU_DIRECT, g_list);
        g_block = NULL;
        g_block_used = g_block_size = g_batch_first = 0;
        g_state = 0xFFFFFFFFu;
    }
    for (y = 0; y < height && y < t->height; y++) {
        const uint8_t *row = (const uint8_t *)((uintptr_t)t->pixels | 0x40000000u) + (size_t)y * t->width * 4u;
        const int      n = width < t->width ? width : t->width;
        memcpy(rgba + (size_t)y * (size_t)width * 4u, row, (size_t)n * 4u);
    }
    return true;
}

uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba) { (void)size; (void)rgba; return MGRT_NONE32; }
void     mgrt_gfx_cube_unload(uint32_t cube) { (void)cube; }

/* --- 3D ------------------------------------------------------------------------------------
 * The core hands clip-space vertices (x, y, z, w; visible for -w <= x, y <= w, 0 <= z <= w).
 * The GU takes three coordinates per vertex, so a draw goes in as (x, y, w) with a projection
 * matrix that rebuilds z: for a perspective projection z is an affine function of w (z = a w +
 * b), found here from the draw's vertices; an orthographic one (w = 1 throughout) goes in as
 * (x, y, z). The GU divides and corrects the texture perspective itself. It does not cut
 * triangles at the edges of the screen (one reaching out of its 4096 x 4096 square is dropped)
 * nor at the near plane, so triangles are cut here at near, far and a guard band.
 * Passes after the surface, at the same depth: specular (added), the second texture of
 * DualTextureEffect (2 * source * destination), the environment sphere map (added; the surface
 * was drawn times 1 - amount), fog (blended toward the fog colour). The alpha test is the GU's. */

#define GUARD_X 7.0f    /* half viewports from the middle: within the 4096 square */
#define GUARD_Y 12.0f

typedef struct {
    float c[4], u, v, u2, v2, d[4], s[3], fog, env[4];
} CV;

static CV      *g_tris;   /* the clipped triangles of a draw, 3 vertices each */
static int      g_tri_cap, g_tri_count;
static bool     g_ortho;
static float    g_za, g_zb;

static void cv_of(const MgrtVertex3D *in, CV *o)
{
    o->c[0] = in->x; o->c[1] = in->y; o->c[2] = in->z; o->c[3] = in->w;
    o->u = in->u; o->v = in->v; o->u2 = in->u2; o->v2 = in->v2;
    memcpy(o->d, in->diffuse, sizeof(o->d));
    memcpy(o->s, in->specular, sizeof(o->s));
    o->fog = in->fog;
    memcpy(o->env, in->env, sizeof(o->env));
}

static void cv_lerp(const CV *a, const CV *b, float t, CV *o)
{
    const float *pa = (const float *)a, *pb = (const float *)b;
    float       *po = (float *)o;
    size_t       i;
    for (i = 0; i < sizeof(CV) / sizeof(float); i++) po[i] = pa[i] + (pb[i] - pa[i]) * t;
}

static float plane(const CV *v, int p)
{
    switch (p) {
    case 0:  return v->c[2] - 1e-4f * v->c[3];     /* near: z >= 0 (a hair inside: the GU drops
                                                      what reaches past its depth range) */
    case 1:  return v->c[3] - v->c[2];             /* far: z <= w */
    case 2:  return GUARD_X * v->c[3] + v->c[0];
    case 3:  return GUARD_X * v->c[3] - v->c[0];
    case 4:  return GUARD_Y * v->c[3] + v->c[1];
    default: return GUARD_Y * v->c[3] - v->c[1];
    }
}

static int outcode(const CV *v)
{
    int p, oc = 0;
    for (p = 0; p < 6; p++) if (plane(v, p) < 0.0f) oc |= 1 << p;
    return oc;
}

static bool tri_room(int more)
{
    if (g_tri_count + more <= g_tri_cap) return true;
    {
        int cap = g_tri_cap > 0 ? g_tri_cap * 2 : 3 * 256;
        CV *grown;
        while (cap < g_tri_count + more) cap *= 2;
        grown = (CV *)realloc(g_tris, sizeof(CV) * (size_t)cap);
        if (grown == NULL) return false;
        g_tris = grown;
        g_tri_cap = cap;
    }
    return true;
}

static void add_triangle(const CV *a, const CV *b, const CV *c)
{
    const int oa = outcode(a), ob = outcode(b), oc = outcode(c);
    CV        buf[2][12];
    int       n = 3, which = 0, p, i;
    if ((oa & ob & oc) != 0) return;
    if ((oa | ob | oc) == 0) {
        if (!tri_room(3)) return;
        g_tris[g_tri_count++] = *a;
        g_tris[g_tri_count++] = *b;
        g_tris[g_tri_count++] = *c;
        return;
    }
    buf[0][0] = *a; buf[0][1] = *b; buf[0][2] = *c;
    for (p = 0; p < 6 && n >= 3; p++) {
        const CV *in = buf[which];
        CV       *out = buf[which ^ 1];
        int       m = 0;
        if (((oa | ob | oc) & (1 << p)) == 0) continue;
        for (i = 0; i < n && m < 11; i++) {
            const CV   *x = &in[i], *y = &in[(i + 1) % n];
            const float dx = plane(x, p), dy = plane(y, p);
            if (dx >= 0.0f) out[m++] = *x;
            if ((dx >= 0.0f) != (dy >= 0.0f)) cv_lerp(x, y, dx / (dx - dy), &out[m++]);
        }
        n = m;
        which ^= 1;
    }
    if (n < 3 || !tri_room((n - 2) * 3)) return;
    for (i = 1; i + 1 < n; i++) {
        g_tris[g_tri_count++] = buf[which][0];
        g_tris[g_tri_count++] = buf[which][i];
        g_tris[g_tri_count++] = buf[which][i + 1];
    }
}

static uint8_t to8(float f)
{
    return (uint8_t)(f <= 0.0f ? 0 : f >= 1.0f ? 255 : (int)(f * 255.0f + 0.5f));
}

static uint32_t abgr_of(float r, float g, float b, float a)
{
    return (uint32_t)to8(r) | ((uint32_t)to8(g) << 8) | ((uint32_t)to8(b) << 16) | ((uint32_t)to8(a) << 24);
}

/* The GU's projection for this draw (see above), and its viewport. */
static void setup_transform(const MgrtState3D *st)
{
    ScePspFMatrix4 m;
    memset(&m, 0, sizeof(m));
    m.x.x = 1.0f;
    m.y.y = 1.0f;
    if (g_ortho) {
        /* in: (x, y, z), w = 1; out z = 2z - 1 (the GU's -1..1) */
        m.z.z = 2.0f;
        m.w.z = -1.0f;
        m.w.w = 1.0f;
    } else {
        /* in: (x, y, w); out z = 2(a w + b) - w, out w = w */
        m.z.z = 2.0f * g_za - 1.0f;
        m.z.w = 1.0f;
        m.w.z = 2.0f * g_zb;
    }
    sceGuSetMatrix(GU_PROJECTION, &m);
    {
        ScePspFMatrix4 identity;
        memset(&identity, 0, sizeof(identity));
        identity.x.x = identity.y.y = identity.z.z = identity.w.w = 1.0f;
        sceGuSetMatrix(GU_VIEW, &identity);
        sceGuSetMatrix(GU_MODEL, &identity);
    }
    {
        const int vx = (int)st->viewport[0], vy = (int)st->viewport[1], vw = (int)st->viewport[2], vh = (int)st->viewport[3];
        sceGuViewport(2048 - g_cur_w / 2 + vx + vw / 2, 2048 - g_cur_h / 2 + vy + vh / 2, vw, vh);
    }
}

/* Writes the triangles of the draw as GU vertices for one pass (0 surface, 1 specular, 2 the
 * second texture, 3 the environment, 4 fog) and draws them. */
static void draw_pass(int pass, int primitive, float tw, float th)
{
    Vertex *out = (Vertex *)sceGuGetMemory((int)(sizeof(Vertex) * (size_t)g_tri_count));
    int     i;
    (void)tw; (void)th;
    if (out == NULL) return;
    for (i = 0; i < g_tri_count; i++) {
        const CV *c = &g_tris[i];
        Vertex   *o = &out[i];
        const float keep = 1.0f - c->fog;
        o->x = c->c[0];
        o->y = c->c[1];
        o->z = g_ortho ? c->c[2] : c->c[3];
        switch (pass) {
        case 0:
            o->u = c->u; o->v = c->v;
            if (c->env[3] > 0.0f && primitive >= 0) {   /* surface under the environment */
                const float k = 1.0f - c->env[3];
                o->abgr = abgr_of(c->d[0] * k, c->d[1] * k, c->d[2] * k, c->d[3]);
            } else {
                o->abgr = abgr_of(c->d[0], c->d[1], c->d[2], c->d[3]);
            }
            break;
        case 1:
            o->u = c->u; o->v = c->v;
            o->abgr = abgr_of(c->s[0] * c->d[3] * keep, c->s[1] * c->d[3] * keep, c->s[2] * c->d[3] * keep, 1.0f);
            break;
        case 2:
            o->u = c->u2; o->v = c->v2;
            o->abgr = 0xFFFFFFFFu;
            break;
        case 3: {
            float dir[3] = { c->env[0], c->env[1], c->env[2] }, a = c->env[3] * c->d[3] * keep;
            mgrt_env_sphere_uv(dir, &o->u, &o->v);
            o->abgr = abgr_of(a, a, a, 1.0f);
            break;
        }
        default:
            o->u = c->u; o->v = c->v;
            o->abgr = 0;   /* the fog colour is the vertex colour (set below), alpha the factor */
            break;
        }
    }
    sceKernelDcacheWritebackRange(out, sizeof(Vertex) * (uint32_t)g_tri_count);
    sceGuDrawArray(primitive == MGRT_PRIM_LINES ? GU_LINES : GU_TRIANGLES, VERTEX_FORMAT | GU_TRANSFORM_3D,
                   g_tri_count, NULL, out);
}

static void bind_texture(uint32_t texture, bool linear, bool wrap)
{
    const Texture *t = texture < MAX_TEXTURES && g_textures[texture].pixels != NULL ? &g_textures[texture] : NULL;
    if (t == NULL) { sceGuDisable(GU_TEXTURE_2D); return; }
    sceGuEnable(GU_TEXTURE_2D);
    sceGuTexMode(t->psm, 0, 0, t->target ? GU_FALSE : GU_TRUE);
    sceGuTexImage(0, t->width, t->height, t->width, t->pixels);
    sceGuTexFilter(linear ? GU_LINEAR : GU_NEAREST, linear ? GU_LINEAR : GU_NEAREST);
    sceGuTexWrap(wrap ? GU_REPEAT : GU_CLAMP, wrap ? GU_REPEAT : GU_CLAMP);
}

static void blend_for(int blend)
{
    switch (blend) {
    case MGRT_BLEND_OPAQUE: sceGuDisable(GU_BLEND); break;
    case MGRT_BLEND_ADDITIVE: sceGuEnable(GU_BLEND); sceGuBlendFunc(GU_ADD, GU_SRC_ALPHA, GU_FIX, 0, 0xFFFFFFFF); break;
    case MGRT_BLEND_NONPREMULTIPLIED: sceGuEnable(GU_BLEND); sceGuBlendFunc(GU_ADD, GU_SRC_ALPHA, GU_ONE_MINUS_SRC_ALPHA, 0, 0); break;
    default: sceGuEnable(GU_BLEND); sceGuBlendFunc(GU_ADD, GU_FIX, GU_ONE_MINUS_SRC_ALPHA, 0xFFFFFFFF, 0); break;
    }
}

void mgrt_gfx_draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                      const uint32_t *indices, int count, const MgrtState3D *state)
{
    bool  specular = false, fog = false, env = false;
    float wmin = 0, wmax = 0, zmin = 0, zmax = 0;
    int   i, imin = 0, imax = 0;

    if (count <= 0) return;
    batch_flush();
    g_state = 0xFFFFFFFFu;   /* the quads' state is set again */

    /* perspective (z affine in w) or orthographic (w = 1) */
    g_ortho = true;
    for (i = 0; i < vertex_count; i++) {
        if (i == 0 || v[i].w < wmin) { wmin = v[i].w; imin = i; zmin = v[i].z; }
        if (i == 0 || v[i].w > wmax) { wmax = v[i].w; imax = i; zmax = v[i].z; }
        if (v[i].w < 0.9999f || v[i].w > 1.0001f) g_ortho = false;
    }
    (void)imin; (void)imax;
    if (!g_ortho) {
        if (wmax - wmin > 1e-6f) {
            g_za = (zmax - zmin) / (wmax - wmin);
            g_zb = zmin - g_za * wmin;
        } else {   /* one w: any depth between 0 and 1 will do, keep z as it is at that w */
            g_za = 0.0f;
            g_zb = zmin;
        }
    }

    /* clip */
    g_tri_count = 0;
    if (primitive == MGRT_PRIM_LINES) {
        for (i = 0; i + 1 < count; i += 2) {
            CV a, b;
            cv_of(&v[indices[i]], &a);
            cv_of(&v[indices[i + 1]], &b);
            if ((outcode(&a) | outcode(&b)) != 0) continue;   /* lines are short: drop those crossing */
            if (!tri_room(2)) break;
            g_tris[g_tri_count++] = a;
            g_tris[g_tri_count++] = b;
        }
    } else {
        for (i = 0; i + 2 < count; i += 3) {
            CV a, b, c;
            cv_of(&v[indices[i]], &a);
            cv_of(&v[indices[i + 1]], &b);
            cv_of(&v[indices[i + 2]], &c);
            add_triangle(&a, &b, &c);
        }
    }
    if (g_tri_count == 0) return;
    for (i = 0; i < g_tri_count; i++) {
        if (g_tris[i].s[0] > 0 || g_tris[i].s[1] > 0 || g_tris[i].s[2] > 0) specular = true;
        if (g_tris[i].fog > 0) fog = true;
    }
    env = state->env_map != MGRT_NONE32 && !state->env_is_cube;
    if (!env) for (i = 0; i < g_tri_count; i++) g_tris[i].env[3] = 0.0f;

    /* surface */
    setup_transform(state);
    sceGuDisable(GU_CULL_FACE);   /* the core culls */
    sceGuEnable(GU_CLIP_PLANES);
    /* the depth buffer is the screen's size: a taller target draws without depth */
    if (state->depth != MGRT_DEPTH_NONE && g_cur_h <= SCREEN_H) {
        sceGuEnable(GU_DEPTH_TEST);
        sceGuDepthFunc(GU_GEQUAL);   /* nearer is larger (depth range 65535 .. 0) */
        sceGuDepthMask(state->depth == MGRT_DEPTH_WRITE ? GU_FALSE : GU_TRUE);
    } else {
        sceGuDisable(GU_DEPTH_TEST);
    }
    if (state->alpha_mode != MGRT_ALPHA_TEST_NONE) {
        const float *t = state->alpha_test;
        const int    ref = (int)(t[0] * 255.0f + 0.999f);
        sceGuEnable(GU_ALPHA_TEST);
        if (state->alpha_mode == MGRT_ALPHA_TEST_LESS)
            sceGuAlphaFunc(t[2] < 0.0f ? GU_GEQUAL : GU_LESS, ref < 0 ? 0 : ref > 255 ? 255 : ref, 0xFF);
        else
            sceGuAlphaFunc(t[2] > 0.0f ? GU_EQUAL : GU_NOTEQUAL, (int)(t[0] * 255.0f + 0.5f), 0xFF);
    }
    bind_texture(texture, g_linear, g_wrap);
    blend_for(g_blend);
    draw_pass(0, primitive, 0, 0);
    sceGuDisable(GU_ALPHA_TEST);

    /* the passes over it: same depth, no depth writes */
    if (specular || fog || env || state->texture2 != MGRT_NONE32) {
        if (state->depth != MGRT_DEPTH_NONE) sceGuDepthFunc(GU_EQUAL);
        sceGuDepthMask(GU_TRUE);
        if (state->texture2 != MGRT_NONE32) {
            bind_texture(state->texture2, state->linear2, state->wrap2);
            sceGuEnable(GU_BLEND);
            sceGuBlendFunc(GU_ADD, GU_OTHER_COLOR, GU_OTHER_COLOR, 0, 0);   /* 2 * source * destination */
            draw_pass(2, primitive, 0, 0);
        }
        if (specular) {
            bind_texture(texture, g_linear, g_wrap);
            sceGuDisable(GU_TEXTURE_2D);
            sceGuEnable(GU_BLEND);
            sceGuBlendFunc(GU_ADD, GU_FIX, GU_FIX, 0xFFFFFFFF, 0xFFFFFFFF);   /* added */
            draw_pass(1, primitive, 0, 0);
        }
        if (env) {
            bind_texture(state->env_map, true, false);
            sceGuEnable(GU_BLEND);
            sceGuBlendFunc(GU_ADD, GU_FIX, GU_FIX, 0xFFFFFFFF, 0xFFFFFFFF);
            draw_pass(3, primitive, 0, 0);
        }
        if (fog) {
            Vertex *dummy = NULL;
            (void)dummy;
            sceGuDisable(GU_TEXTURE_2D);
            sceGuEnable(GU_BLEND);
            sceGuBlendFunc(GU_ADD, GU_SRC_ALPHA, GU_ONE_MINUS_SRC_ALPHA, 0, 0);
            /* the vertex colour: fog colour, alpha the fog factor */
            for (i = 0; i < g_tri_count; i++) g_tris[i].d[3] = g_tris[i].fog;
            {
                Vertex *out = (Vertex *)sceGuGetMemory((int)(sizeof(Vertex) * (size_t)g_tri_count));
                const uint32_t rgb = abgr_of(state->fog_color[0], state->fog_color[1], state->fog_color[2], 0.0f);
                if (out != NULL) {
                    for (i = 0; i < g_tri_count; i++) {
                        const CV *c = &g_tris[i];
                        out[i].u = c->u; out[i].v = c->v;
                        out[i].abgr = rgb | ((uint32_t)to8(c->fog) << 24);
                        out[i].x = c->c[0]; out[i].y = c->c[1]; out[i].z = g_ortho ? c->c[2] : c->c[3];
                    }
                    sceKernelDcacheWritebackRange(out, sizeof(Vertex) * (uint32_t)g_tri_count);
                    sceGuDrawArray(primitive == MGRT_PRIM_LINES ? GU_LINES : GU_TRIANGLES, VERTEX_FORMAT | GU_TRANSFORM_3D,
                                   g_tri_count, NULL, out);
                }
            }
        }
    }
    /* back to the quads' state */
    sceGuDepthMask(GU_FALSE);
    sceGuDisable(GU_DEPTH_TEST);
    sceGuViewport(2048, 2048, g_cur_w, g_cur_h);
}

/* --- 3D in hardware --------------------------------------------------------------------------
 * A BasicEffect draw that needs no clipping goes to the GU as it is: World, View and Projection
 * as its matrices, BasicEffect's three directional lights as GU lights (diffuse, specular with
 * the specular power, the emissive + ambient term as the material's emissive colour), the
 * texture scaled to the stored texture, culling by the GU. The vertices are repacked into the
 * GU's order (texture, colour, normal, position) in the display list; nothing is shaded by the
 * CPU. Whether it needs clipping: the corners of the vertices' bounding box in clip space must
 * all be inside near, far and the guard band (the box is convex, so then every vertex is).
 * Differences to BasicEffect: the GU's specular uses a viewer at infinity (BasicEffect the eye
 * position), and colours are 8 bits per channel (light colours above 1 are cut). */

static bool direct_inside(const MgrtDraw3D *d, float *centre)
{
    float lo[3], hi[3];
    int   i, k;
    for (i = 0; i < d->vertex_count; i++) {
        float p[3];
        memcpy(p, d->vertices + (size_t)i * (size_t)d->stride + d->position, sizeof(p));
        for (k = 0; k < 3; k++) {
            if (i == 0 || p[k] < lo[k]) lo[k] = p[k];
            if (i == 0 || p[k] > hi[k]) hi[k] = p[k];
        }
    }
    for (i = 0; i < 8; i++) {
        const float *m = d->wvp;
        const float  x = (i & 1) ? hi[0] : lo[0], y = (i & 2) ? hi[1] : lo[1], z = (i & 4) ? hi[2] : lo[2];
        CV           c;
        for (k = 0; k < 4; k++) c.c[k] = x * m[k] + y * m[4 + k] + z * m[8 + k] + m[12 + k];
        if (c.c[3] <= 1e-6f || outcode(&c) != 0) return false;
    }
    for (k = 0; k < 3; k++) centre[k] = (lo[k] + hi[k]) * 0.5f;
    return true;
}

static uint32_t abgr3(const float *rgb, float a)
{
    return abgr_of(rgb[0], rgb[1], rgb[2], a);
}

bool mgrt_gfx_draw_3d_direct(const MgrtDraw3D *d, const MgrtState3D *state)
{
    static const int prims[4] = { GU_TRIANGLES, GU_TRIANGLE_STRIP, GU_LINES, GU_LINE_STRIP };
    const bool  lines = d->primitive >= 2, strip = d->primitive == 1 || d->primitive == 3;
    const int   n = strip ? d->primitive_count + (lines ? 1 : 2) : d->primitive_count * (lines ? 2 : 3);
    const bool  tex = d->texture >= 0 && d->texture_handle != MGRT_NONE32, color = !d->lighting;
    const int   words = (tex ? 2 : 0) + (color ? 1 : 0) + (d->lighting ? 3 : 0) + 3;
    const uint32_t unlit = color && !d->vertex_color ? abgr_of(d->diffuse[0], d->diffuse[1], d->diffuse[2], d->diffuse[3]) : 0;
    uint16_t   *idx = NULL;
    uint32_t   *out;
    int         i, format;
    ScePspFMatrix4 world, view, proj;
    float       centre[3], rot[3][3];   /* rot: columns x, y, z of the lighting space (see below) */

#ifdef MGRT_PSP_NO_DIRECT
    return false;
#endif
    if (d->primitive < 0 || d->primitive > 3 || d->position < 0 || d->vertex_count <= 0 || d->vertex_count > 65535) return false;
    if (!direct_inside(d, centre)) return false;
    if (d->indices != NULL) {
        idx = (uint16_t *)sceGuGetMemory((int)(((size_t)n * 2u + 3u) & ~3u));
        if (idx == NULL) return false;
        for (i = 0; i < n; i++) {
            const uint32_t v = d->index_size == 2 ? ((const uint16_t *)d->indices)[i] : ((const uint32_t *)d->indices)[i];
            if (v >= (uint32_t)d->vertex_count) return false;   /* (the list keeps what was taken) */
            idx[i] = (uint16_t)v;
        }
    } else if (n > d->vertex_count) {
        return false;
    }
    batch_flush();
    g_state = 0xFFFFFFFFu;

    /* the vertices in the GU's order */
    out = (uint32_t *)sceGuGetMemory((int)((size_t)d->vertex_count * (size_t)words * 4u));
    if (out == NULL) return false;
    {
        uint32_t *o = out;
        for (i = 0; i < d->vertex_count; i++) {
            const uint8_t *src = d->vertices + (size_t)i * (size_t)d->stride;
            if (tex) {
                float uv[2];
                memcpy(uv, src + d->texture, sizeof(uv));
                memcpy(o, uv, sizeof(uv));
                o += 2;
            }
            if (color) {
                if (d->vertex_color) {
                    const uint8_t *c = src + d->color;   /* XNA Color: r, g, b, a bytes as the GU's 8888 */
                    *o++ = abgr_of(d->diffuse[0] * (float)c[0] / 255.0f, d->diffuse[1] * (float)c[1] / 255.0f,
                                   d->diffuse[2] * (float)c[2] / 255.0f, d->diffuse[3] * (float)c[3] / 255.0f);
                } else {
                    *o++ = unlit;
                }
            }
            if (d->lighting) {
                memcpy(o, src + d->normal, 12);
                o += 3;
            }
            memcpy(o, src + d->position, 12);
            o += 3;
        }
    }
    format = (tex ? GU_TEXTURE_32BITF : 0) | (color ? GU_COLOR_8888 : 0) | (d->lighting ? GU_NORMAL_32BITF : 0) |
             GU_VERTEX_32BITF | (idx != NULL ? GU_INDEX_16BIT : 0) | GU_TRANSFORM_3D;

    /* matrices: XNA's memory layout is the GU's; the projection's z goes from 0..w to -w..w.
     * The GU lights in the space after its model matrix with the viewer at infinity on +z;
     * BasicEffect's specular uses the direction to the eye. So the lighting space is the world
     * turned (R) so that the direction from the draw's centre to the eye is +z: model World R,
     * view R^T View (positions unchanged), lights turned by R. Exact at the centre. */
    {
        const float *w = d->world;
        float c[3], z[3], x[3], y[3], len;
        int   a, b, k;
        for (k = 0; k < 3; k++) c[k] = centre[0] * w[k] + centre[1] * w[4 + k] + centre[2] * w[8 + k] + w[12 + k];
        for (k = 0; k < 3; k++) z[k] = d->eye[k] - c[k];
        len = sqrtf(z[0] * z[0] + z[1] * z[1] + z[2] * z[2]);
        if (len > 1e-6f) { z[0] /= len; z[1] /= len; z[2] /= len; } else { z[0] = 0; z[1] = 0; z[2] = 1; }
        /* x = up cross z, with an up not along z */
        if (fabsf(z[1]) < 0.9f) { x[0] = z[2]; x[1] = 0; x[2] = -z[0]; }
        else                    { x[0] = 0; x[1] = -z[2]; x[2] = z[1]; }
        len = sqrtf(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]);
        x[0] /= len; x[1] /= len; x[2] /= len;
        y[0] = z[1] * x[2] - z[2] * x[1];
        y[1] = z[2] * x[0] - z[0] * x[2];
        y[2] = z[0] * x[1] - z[1] * x[0];
        for (k = 0; k < 3; k++) { rot[k][0] = x[k]; rot[k][1] = y[k]; rot[k][2] = z[k]; }
        /* world R: row vectors, so each row of World times R */
        {
            float *o = (float *)&world;
            for (a = 0; a < 4; a++) {
                for (b = 0; b < 3; b++) o[a * 4 + b] = w[a * 4] * rot[0][b] + w[a * 4 + 1] * rot[1][b] + w[a * 4 + 2] * rot[2][b];
                o[a * 4 + 3] = w[a * 4 + 3];
            }
        }
        /* R^T View: the first three rows are combinations of View's rows */
        {
            const float *v = d->view;
            float       *o = (float *)&view;
            for (a = 0; a < 3; a++)
                for (b = 0; b < 4; b++) o[a * 4 + b] = rot[0][a] * v[b] + rot[1][a] * v[4 + b] + rot[2][a] * v[8 + b];
            for (b = 0; b < 4; b++) o[12 + b] = v[12 + b];
        }
    }
    memcpy(&proj, d->projection, sizeof(proj));
    proj.x.z = 2.0f * proj.x.z - proj.x.w;
    proj.y.z = 2.0f * proj.y.z - proj.y.w;
    proj.z.z = 2.0f * proj.z.z - proj.z.w;
    proj.w.z = 2.0f * proj.w.z - proj.w.w;
    sceGuSetMatrix(GU_PROJECTION, &proj);
    sceGuSetMatrix(GU_VIEW, &view);
    sceGuSetMatrix(GU_MODEL, &world);
    {
        const int vx = (int)state->viewport[0], vy = (int)state->viewport[1], vw = (int)state->viewport[2], vh = (int)state->viewport[3];
        sceGuViewport(2048 - g_cur_w / 2 + vx + vw / 2, 2048 - g_cur_h / 2 + vy + vh / 2, vw, vh);
    }

    /* lights */
    if (d->lighting) {
        int k;
        sceGuEnable(GU_LIGHTING);
        sceGuLightMode(GU_SEPARATE_SPECULAR_COLOR);   /* specular added after the texture */
        sceGuAmbient(0xFF000000u);                    /* the ambient term is in the emissive colour */
        sceGuModelColor(abgr3(d->emissive, 0.0f), 0, abgr_of(d->diffuse[0], d->diffuse[1], d->diffuse[2], 0.0f),
                        abgr3(d->specular, 0.0f));
        sceGuAmbientColor((uint32_t)to8(d->diffuse[3]) << 24);   /* the alpha of the lit colour */
        sceGuSpecular(d->specular_power);
        for (k = 0; k < 3; k++) {
            const float *ld = d->light_diffuse[k], *ls = d->light_specular[k], *dir = d->light_dir[k];
            const float  len = sqrtf(dir[0] * dir[0] + dir[1] * dir[1] + dir[2] * dir[2]);
            ScePspFVector3 to_light;
            if ((ld[0] == 0 && ld[1] == 0 && ld[2] == 0 && ls[0] == 0 && ls[1] == 0 && ls[2] == 0) || len <= 0.0f) {
                sceGuDisable(GU_LIGHT0 + k);
                continue;
            }
            /* toward the light, turned into the lighting space: (L . x, L . y, L . z) */
            to_light.x = -(dir[0] * rot[0][0] + dir[1] * rot[1][0] + dir[2] * rot[2][0]) / len;
            to_light.y = -(dir[0] * rot[0][1] + dir[1] * rot[1][1] + dir[2] * rot[2][1]) / len;
            to_light.z = -(dir[0] * rot[0][2] + dir[1] * rot[1][2] + dir[2] * rot[2][2]) / len;
            sceGuLight(k, GU_DIRECTIONAL, GU_DIFFUSE_AND_SPECULAR, &to_light);
            sceGuLightColor(k, GU_AMBIENT, 0);
            sceGuLightColor(k, GU_DIFFUSE, abgr3(ld, 0.0f));
            sceGuLightColor(k, GU_SPECULAR, abgr3(ls, 0.0f));
            sceGuEnable(GU_LIGHT0 + k);
        }
        sceGuDisable(GU_LIGHT3);
    }

    /* culling: XNA culls by the winding on the screen */
    if (d->cull != 0 && !lines) {
        sceGuEnable(GU_CULL_FACE);
        sceGuFrontFace(d->cull == 2 ? GU_CW : GU_CCW);
    } else {
        sceGuDisable(GU_CULL_FACE);
    }
    sceGuEnable(GU_CLIP_PLANES);
    if (state->depth != MGRT_DEPTH_NONE && g_cur_h <= SCREEN_H) {
        sceGuEnable(GU_DEPTH_TEST);
        sceGuDepthFunc(GU_GEQUAL);
        sceGuDepthMask(state->depth == MGRT_DEPTH_WRITE ? GU_FALSE : GU_TRUE);
    } else {
        sceGuDisable(GU_DEPTH_TEST);
    }
    if (state->alpha_mode != MGRT_ALPHA_TEST_NONE) {
        const float *t = state->alpha_test;
        const int    ref = (int)(t[0] * 255.0f + 0.999f);
        sceGuEnable(GU_ALPHA_TEST);
        if (state->alpha_mode == MGRT_ALPHA_TEST_LESS)
            sceGuAlphaFunc(t[2] < 0.0f ? GU_GEQUAL : GU_LESS, ref < 0 ? 0 : ref > 255 ? 255 : ref, 0xFF);
        else
            sceGuAlphaFunc(t[2] > 0.0f ? GU_EQUAL : GU_NOTEQUAL, (int)(t[0] * 255.0f + 0.5f), 0xFF);
    }
    if (tex) {
        bind_texture(d->texture_handle, g_linear, g_wrap);
        sceGuTexScale(d->us, d->vs);
    } else {
        sceGuDisable(GU_TEXTURE_2D);
    }
    blend_for(g_blend);
    sceGuDrawArray(prims[d->primitive], format, n, idx, out);

    /* back to the quads' state */
    sceGuTexScale(1.0f, 1.0f);
    sceGuDisable(GU_ALPHA_TEST);
    sceGuDisable(GU_LIGHTING);
    sceGuDisable(GU_CULL_FACE);
    sceGuDepthMask(GU_FALSE);
    sceGuDisable(GU_DEPTH_TEST);
    sceGuViewport(2048, 2048, g_cur_w, g_cur_h);
    return true;
}
