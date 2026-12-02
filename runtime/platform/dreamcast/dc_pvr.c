/* Dreamcast graphics straight on the PowerVR, through KallistiOS' PVR API (adapted from the
 * Godot Retro Runtime's dc_pvr.c).
 *
 * 2D so far: every quad goes into the translucent list in call order, without a depth test,
 * so each quad lies over the ones before it, as SpriteBatch expects. Submission is direct
 * (pvr_prim through the store queues). Polygon headers are only written when the state
 * changes. Textures are the baked 16-bit formats, row by row (not twiddled yet). */
#include <malloc.h>
#include <math.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>

#include <kos.h>
#include <dc/pvr.h>

#include <sh4zam/shz_sh4zam.h>

#include "../../core/mgrt_core.h"
#include "../../core/mgrt_platform.h"
#include "dc_gfx.h"

#define MAX_TEXTURES 256

typedef struct {
    pvr_ptr_t pixels; /* NULL: free slot */
    uint16_t  width, height;
    int       format;
    /* a render target: rendered into with pvr_scene_begin_rtt, render_w x render_h of it */
    bool      target;
    uint16_t  render_w, render_h;
} Texture;

static Texture  g_textures[MAX_TEXTURES];
static uint32_t g_state;          /* the polygon header in effect, see begin_poly */
static int      g_blend = MGRT_BLEND_ALPHA;
static bool     g_linear = true, g_wrap;
static float    g_clip[4] = { 0.0f, 0.0f, 640.0f, 480.0f };
static bool     g_clipping;

bool dc_gfx_init(void)
{
    pvr_init_params_t params;

    memset(&params, 0, sizeof(params));
    params.opb_sizes[PVR_LIST_OP_POLY] = PVR_BINSIZE_16;
    params.opb_sizes[PVR_LIST_TR_POLY] = PVR_BINSIZE_32;
    params.opb_sizes[PVR_LIST_PT_POLY] = PVR_BINSIZE_16;   /* AlphaTestEffect */
    params.vertex_buf_size = 512 * 1024;
    params.autosort_disabled = 1;   /* translucent polygons in submission order */
    if (pvr_init(&params) < 0) {
        printf("mgrt: pvr_init failed\n");
        return false;
    }
    return true;
}

void dc_gfx_shutdown(void)
{
    pvr_shutdown();
}

void mgrt_gfx_screen_size(int *width, int *height)
{
    *width = 640;
    *height = 480;
}

/* Scenes. The PVR renders a whole scene at a time, into the screen or (render to texture)
 * into a target. A scene opens when something is first drawn into its target and closes when
 * the target changes or the frame ends; scenes render in that order, so a target drawn first
 * is ready when the screen scene uses it. Drawing into the screen, then into a target, then
 * into the screen again in one frame is not possible: the first part is shown as a frame of
 * its own (warned once). */
/* Once a game has render targets, what is drawn into the screen is collected in RAM and
 * handed to the PVR when the frame ends: drawing into the screen, then into a target, then
 * into the screen again keeps its order (a PVR scene cannot be interrupted). Games without
 * render targets submit directly. */
static bool     g_buffering, g_buffering_next;
static uint8_t *g_buf;
static size_t   g_buf_len, g_buf_cap;

static uint32_t g_cur_target_for_emit(void);

/* Alpha-tested polygons (AlphaTestEffect) go into the punch-through list, which keeps pixels
 * whose alpha is at least PT_ALPHA_REF. A scene's lists are submitted one after the other, so
 * they are collected here, one buffer for the screen and one for the open target scene, and
 * submitted when the scene closes. The PVR renders the punch-through list before the
 * translucent one, which holds everything else: alpha-tested polygons come first in the
 * frame (what is drawn later still depth-tests against them, but a sprite drawn earlier
 * without depth covers them), and there is one reference per frame. */
typedef struct { uint8_t *data; size_t len, cap; } TaBuffer;
static TaBuffer g_pt_screen, g_pt_target;
static bool     g_pt;            /* emit() goes to the punch-through buffer */
static uint32_t g_pt_state = 0xFFFFFFFFu;   /* polygon header in effect there */

static void buffer_add(TaBuffer *b, const void *data, size_t size)
{
    if (b->len + size > b->cap) {
        size_t   cap = b->cap != 0 ? b->cap * 2 : 16 * 1024;
        uint8_t *grown;
        while (cap < b->len + size) cap *= 2;
        grown = (uint8_t *)memalign(32, cap);
        if (grown == NULL) return;
        if (b->len != 0) memcpy(grown, b->data, b->len);
        free(b->data);
        b->data = grown;
        b->cap = cap;
    }
    memcpy(b->data + b->len, data, size);
    b->len += size;
}

/* Adds TA data (headers, vertices; multiples of 32 bytes) to the open scene or the buffer. */
static void emit(const void *data, size_t size)
{
    if (g_pt) {
        buffer_add(g_cur_target_for_emit() == MGRT_NONE32 ? &g_pt_screen : &g_pt_target, data, size);
        return;
    }
    if (g_buffering && g_cur_target_for_emit() == MGRT_NONE32) {
        if (g_buf_len + size > g_buf_cap) {
            size_t   cap = g_buf_cap != 0 ? g_buf_cap * 2 : 64 * 1024;
            uint8_t *grown;
            while (cap < g_buf_len + size) cap *= 2;
            grown = (uint8_t *)memalign(32, cap);
            if (grown == NULL) return;
            if (g_buf_len != 0) memcpy(grown, g_buf, g_buf_len);
            free(g_buf);
            g_buf = grown;
            g_buf_cap = cap;
        }
        memcpy(g_buf + g_buf_len, data, size);
        g_buf_len += size;
        return;
    }
    pvr_prim(data, size);
}

static uint32_t g_screen_clear;               /* the back buffer's colour (first Clear) */
static uint32_t g_cur_target = MGRT_NONE32;   /* what draws go into */
static uint32_t g_scene_target;               /* the open scene's target */
static bool     g_scene_open, g_screen_done;
static int      g_cur_w = 640, g_cur_h = 480;

static void close_scene(void)
{
    TaBuffer *pt;
    if (!g_scene_open) return;
    pvr_list_finish();
    pt = g_scene_target == MGRT_NONE32 ? &g_pt_screen : &g_pt_target;
    if (pt->len != 0) {
        pvr_list_begin(PVR_LIST_PT_POLY);
        pvr_prim(pt->data, pt->len);
        pvr_list_finish();
        pt->len = 0;
    }
    g_pt_state = 0xFFFFFFFFu;
    pvr_scene_finish();
    g_scene_open = false;
    if (g_scene_target == MGRT_NONE32) g_screen_done = true;
}

static uint32_t g_cur_target_for_emit(void) { return g_cur_target; }

static void ensure_scene(void)
{
    if (g_scene_open) return;
    if (g_buffering && g_cur_target == MGRT_NONE32) return;   /* collected, see emit */
    if (g_cur_target == MGRT_NONE32 && g_screen_done) {
        static bool warned;
        if (!warned) printf("mgrt: drawing to the screen again after a render target in one frame: shown as two frames\n");
        warned = true;
    }
    if (g_mgrt_profile) {
        const uint64_t t0 = timer_us_gettime64();
        pvr_wait_ready();
        mgrt_profile_add(MGRT_PROF_WAIT, timer_us_gettime64() - t0);
    } else {
        pvr_wait_ready();
    }
    if (g_cur_target == MGRT_NONE32) {
        pvr_set_bg_color((float)(g_screen_clear >> 24) * (1.0f / 255.0f),
                         (float)((g_screen_clear >> 16) & 0xFFu) * (1.0f / 255.0f),
                         (float)((g_screen_clear >> 8) & 0xFFu) * (1.0f / 255.0f));
        pvr_scene_begin();
    } else {
        const Texture *t = &g_textures[g_cur_target];
        /* whole 32x32 tiles (the PVR renders tiles; the texture is a power of two anyway) */
        pvr_scene_begin_rtt(t->pixels, (t->render_w + 31u) & ~31u, (t->render_h + 31u) & ~31u, t->width);
    }
    pvr_list_begin(PVR_LIST_TR_POLY);
    g_scene_open = true;
    g_scene_target = g_cur_target;
    g_state = 0xFFFFFFFFu;
}

void mgrt_gfx_begin_frame(uint32_t clear_rgba)
{
    g_buffering = g_buffering_next;
    g_buf_len = 0;
    g_screen_clear = clear_rgba;
    g_screen_done = false;
    g_cur_target = MGRT_NONE32;
    g_cur_w = 640;
    g_cur_h = 480;
    g_clipping = false;
}

uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h)
{
    int      w = 8, h = 8;
    uint32_t i;

    while (w < width) w <<= 1;
    while (h < height) h <<= 1;
    if (w > 1024 || h > 1024) return MGRT_NONE32;
    g_buffering_next = true;   /* from the next frame on (one may be under way) */
    for (i = 0; i < MAX_TEXTURES; i++) {
        Texture *t = &g_textures[i];
        if (t->pixels == NULL) {
            t->pixels = pvr_mem_malloc((size_t)w * (size_t)h * 2u);
            if (t->pixels == NULL) {
                printf("mgrt: no video memory for a render target of %d x %d\n", width, height);
                return MGRT_NONE32;
            }
            t->width = (uint16_t)w;
            t->height = (uint16_t)h;
            t->format = PVR_TXRFMT_RGB565 | PVR_TXRFMT_NONTWIDDLED;   /* what render to texture writes */
            t->target = true;
            t->render_w = (uint16_t)width;
            t->render_h = (uint16_t)height;
            *stored_w = (uint16_t)w;
            *stored_h = (uint16_t)h;
            return i;
        }
    }
    return MGRT_NONE32;
}

void mgrt_gfx_set_target(uint32_t target)
{
    if (target != MGRT_NONE32 && (target >= MAX_TEXTURES || !g_textures[target].target)) target = MGRT_NONE32;
    if (target == g_cur_target) return;
    g_state = 0xFFFFFFFFu;   /* headers are per destination */
    if (g_scene_open) {
        if (g_scene_target == MGRT_NONE32) {
            static bool warned;
            if (!warned) printf("mgrt: a render target set after drawing to the screen: the screen so far is shown as a frame\n");
            warned = true;
        }
        close_scene();
    }
    g_cur_target = target;
    g_cur_w = target == MGRT_NONE32 ? 640 : g_textures[target].render_w;
    g_cur_h = target == MGRT_NONE32 ? 480 : g_textures[target].render_h;
    g_clip[0] = g_clip[1] = 0.0f;
    g_clip[2] = (float)g_cur_w;
    g_clip[3] = (float)g_cur_h;
    g_clipping = false;
}

/* A Clear after the scene began (or of a target): an opaque rectangle that also sets the depth
 * to the farthest value, so 3D drawn after it is in front. */
void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1)
{
    const float xy[8] = { (float)x0, (float)y0, (float)x1, (float)y0, (float)x1, (float)y1, (float)x0, (float)y1 };
    static const int order[4] = { 0, 1, 3, 2 };
    const uint32_t argb = (rgba >> 8) | 0xFF000000u;
    pvr_poly_cxt_t cxt;
    pvr_poly_hdr_t hdr;
    int            i;

    ensure_scene();
    pvr_poly_cxt_col(&cxt, PVR_LIST_TR_POLY);
    cxt.blend.src = PVR_BLEND_ONE;
    cxt.blend.dst = PVR_BLEND_ZERO;
    cxt.gen.culling = PVR_CULLING_NONE;
    cxt.depth.comparison = PVR_DEPTHCMP_ALWAYS;
    cxt.depth.write = PVR_DEPTHWRITE_ENABLE;
    pvr_poly_compile(&hdr, &cxt);
    emit(&hdr, sizeof(hdr));
    for (i = 0; i < 4; i++) {
        pvr_vertex_t v;
        const int    c = order[i];
        v.flags = i == 3 ? PVR_CMD_VERTEX_EOL : PVR_CMD_VERTEX;
        v.x = xy[c * 2];
        v.y = xy[c * 2 + 1];
        v.z = 0.0001f;   /* 1/w: the farthest */
        v.u = v.v = 0.0f;
        v.argb = argb;
        v.oargb = 0;
        emit(&v, sizeof(v));
    }
    g_state = 0xFFFFFFFFu;
}

/* Reads a target back (VRAM, RGB565) once the PVR has rendered it. */
bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height)
{
    const Texture *t;
    int            x, y;

    if (target >= MAX_TEXTURES || !g_textures[target].target) return false;
    t = &g_textures[target];
    if (g_scene_open && g_scene_target == target) close_scene();
    /* KallistiOS starts the render when the TA is done (ta_busy is cleared then): wait for
     * that, then for the render */
    pvr_wait_ready();
    pvr_wait_render_done();
    for (y = 0; y < height && y < t->render_h; y++)
        for (x = 0; x < width && x < t->render_w; x++) {
            const uint16_t v = ((volatile uint16_t *)t->pixels)[y * t->width + x];
            uint8_t       *o = rgba + ((size_t)y * (size_t)width + (size_t)x) * 4u;
            o[0] = (uint8_t)(((v >> 11) & 31) * 255 / 31);
            o[1] = (uint8_t)(((v >> 5) & 63) * 255 / 63);
            o[2] = (uint8_t)((v & 31) * 255 / 31);
            o[3] = 255;
        }
    return true;
}

/* The PVR's user clip works on 32x32 tiles only, so the clip rectangle is applied here:
 * axis-aligned quads (all of SpriteBatch without rotation) are cut to it, with their texture
 * coordinates; rotated quads are drawn whole. */
void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1)
{
    g_clip[0] = (float)x0;
    g_clip[1] = (float)y0;
    g_clip[2] = (float)x1;
    g_clip[3] = (float)y1;
    g_clipping = x0 > 0 || y0 > 0 || x1 < g_cur_w || y1 < g_cur_h;
}

static float clampf(float v, float lo, float hi)
{
    return shz_clampf(v, lo, hi);
}

/* Cuts an axis-aligned quad to the clip rectangle. Returns false if nothing is left. */
static bool clip_quad(const float *xy, const float *uv, float *cxy, float *cuv)
{
    const float e1x = xy[2] - xy[0], e1y = xy[3] - xy[1];   /* TL -> TR */
    const float e2x = xy[6] - xy[0], e2y = xy[7] - xy[1];   /* TL -> BL */
    const float det = e1x * e2y - e1y * e2x;
    float minx = xy[0], maxx = xy[0], miny = xy[1], maxy = xy[1];
    int   i;

    for (i = 1; i < 4; i++) {
        if (xy[i * 2] < minx) minx = xy[i * 2];
        if (xy[i * 2] > maxx) maxx = xy[i * 2];
        if (xy[i * 2 + 1] < miny) miny = xy[i * 2 + 1];
        if (xy[i * 2 + 1] > maxy) maxy = xy[i * 2 + 1];
    }
    if (maxx <= g_clip[0] || minx >= g_clip[2] || maxy <= g_clip[1] || miny >= g_clip[3] || det == 0.0f)
        return false;
    for (i = 0; i < 4; i++) {
        const float x = clampf(xy[i * 2], g_clip[0], g_clip[2]);
        const float y = clampf(xy[i * 2 + 1], g_clip[1], g_clip[3]);
        const float px = x - xy[0], py = y - xy[1];
        const float s = (px * e2y - py * e2x) / det;
        const float t = (e1x * py - e1y * px) / det;
        cxy[i * 2] = x;
        cxy[i * 2 + 1] = y;
        cuv[i * 2] = uv[0] + s * (uv[2] - uv[0]) + t * (uv[6] - uv[0]);
        cuv[i * 2 + 1] = uv[1] + s * (uv[3] - uv[1]) + t * (uv[7] - uv[1]);
    }
    return true;
}

/* The profiling overlay: up to 4 lines of 42 characters in the BIOS font (12x24), a 512x128
 * RGB565 texture drawn at the top left, remade when the text changes. */
static uint32_t g_overlay = MGRT_NONE32;
static bool     g_overlay_on;

void mgrt_gfx_overlay(const char *text)
{
    static struct { MgrtTextureAsset head; uint16_t pixels[512 * 128]; } o;
    int line = 0, n = (int)strlen(text != NULL ? text : "");

    if (g_overlay != MGRT_NONE32) mgrt_gfx_texture_unload(g_overlay);
    g_overlay = MGRT_NONE32;
    g_overlay_on = text != NULL && n > 0;
    if (!g_overlay_on) return;
    memset(&o, 0, sizeof(o));
    o.head.stored_width = o.head.content_width = o.head.width = 512;
    o.head.stored_height = o.head.content_height = o.head.height = 128;
    o.head.format = MGRT_TEX_RGB565;
    for (line = 0; line < 4 && line * 42 < n; line++) {
        char part[43];
        int  k = n - line * 42 < 42 ? n - line * 42 : 42;
        memcpy(part, text + line * 42, (size_t)k);
        part[k] = 0;
        bfont_draw_str(o.pixels + line * 24 * 512 + 4, 512, true, part);
    }
    g_overlay = mgrt_gfx_texture_load(&o.head);
}

void mgrt_gfx_end_frame(void)
{
    if (g_cur_target != MGRT_NONE32) mgrt_gfx_set_target(MGRT_NONE32);
    if (g_buffering) {
        /* the screen scene now, with what was collected */
        g_buffering = false;
        ensure_scene();
        if (g_buf_len != 0) pvr_prim(g_buf, g_buf_len);
        g_buf_len = 0;
        g_state = 0xFFFFFFFFu;
    }
    ensure_scene();   /* the screen scene, also when nothing was drawn into it */
    if (g_overlay_on && g_overlay != MGRT_NONE32) {
        static const float xy[8] = { 0, 0, 512, 0, 512, 128, 0, 128 };
        static const float uv[8] = { 0, 0, 1, 0, 1, 1, 0, 1 };
        const int  blend = g_blend;
        const bool clipping = g_clipping;
        g_blend = MGRT_BLEND_OPAQUE;
        g_clipping = false;
        mgrt_gfx_draw_quad(g_overlay, xy, uv, 0xFFFFFFFFu);
        g_blend = blend;
        g_clipping = clipping;
    }
    /* The frame is shown at the next vertical blank. */
    close_scene();
}

uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture)
{
    const uint32_t rows = texture->stored_rows != 0 ? texture->stored_rows : texture->stored_height;
    const uint32_t size = (uint32_t)texture->stored_width * rows * 2u;
    int            format;
    uint32_t       i;

    switch (texture->format) {
    case MGRT_TEX_RGB565:   format = PVR_TXRFMT_RGB565; break;
    case MGRT_TEX_ARGB1555: format = PVR_TXRFMT_ARGB1555; break;
    case MGRT_TEX_ARGB4444: format = PVR_TXRFMT_ARGB4444; break;
    default:              return MGRT_NONE32;
    }
    for (i = 0; i < MAX_TEXTURES; i++) {
        Texture *t = &g_textures[i];
        if (t->pixels == NULL) {
            t->pixels = pvr_mem_malloc(size);
            if (t->pixels == NULL) {
                printf("mgrt: no video memory for a texture of %u x %u\n",
                       (unsigned)texture->stored_width, (unsigned)texture->stored_height);
                return MGRT_NONE32;
            }
            pvr_txr_load(texture + 1, t->pixels, size);
            t->width = texture->stored_width;
            t->height = texture->stored_height;
            t->format = format | PVR_TXRFMT_NONTWIDDLED;
            t->target = false;
            return i;
        }
    }
    return MGRT_NONE32;
}

void mgrt_gfx_texture_caps(MgrtTextureCaps *caps)
{
    caps->rgba8 = false;
    caps->pow2 = true;
    caps->min_size = 8;      /* PVR: 8 .. 1024 */
    caps->max_size = 1024;
    caps->cube_maps = false;   /* the core makes sphere maps (EnvironmentMapEffect) */
}

bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture)
{
    Texture *t;
    int      format;

    if (handle >= MAX_TEXTURES || g_textures[handle].pixels == NULL) return false;
    t = &g_textures[handle];
    switch (texture->format) {
    case MGRT_TEX_RGB565:   format = PVR_TXRFMT_RGB565; break;
    case MGRT_TEX_ARGB1555: format = PVR_TXRFMT_ARGB1555; break;
    case MGRT_TEX_ARGB4444: format = PVR_TXRFMT_ARGB4444; break;
    default:              return false;
    }
    if (t->width != texture->stored_width || t->height != texture->stored_height ||
        t->format != (format | PVR_TXRFMT_NONTWIDDLED))
        return false;
    /* The frame that is on its way to the screen may still read the old pixels. */
    pvr_wait_render_done();
    pvr_txr_load(texture + 1, t->pixels, (uint32_t)t->width * t->height * 2u);
    return true;
}

void mgrt_gfx_texture_unload(uint32_t handle)
{
    if (handle < MAX_TEXTURES && g_textures[handle].pixels != NULL) {
        /* The frame that is on its way to the screen may still use the texture. */
        pvr_wait_render_done();
        pvr_mem_free(g_textures[handle].pixels);
        g_textures[handle].pixels = NULL;
        g_textures[handle].target = false;
    }
}

void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap)
{
    g_blend = blend;
    g_linear = linear_filter;
    g_wrap = wrap;
}

/* 3D modes of begin_poly: depth (MGRT_DEPTH_*), offset colour (specular), vertex fog. */
#define MODE_2D       0u
#define MODE_3D       0x10u
#define MODE_SPECULAR 0x20u
#define MODE_FOG      0x40u
#define MODE_MODULATE 0x80u   /* DualTextureEffect's second pass: 2 * source * destination */

/* Writes a polygon header when texture or render state differ from the one in effect. */
static void begin_poly(uint32_t texture, uint32_t mode)
{
    const Texture *t = texture < MAX_TEXTURES && g_textures[texture].pixels != NULL ? &g_textures[texture] : NULL;
    const uint32_t state = (t != NULL ? texture + 1u : 0u) | ((uint32_t)g_blend << 16) |
                           (g_linear ? 1u << 20 : 0u) | (g_wrap ? 1u << 21 : 0u) | (mode << 24);
    pvr_poly_cxt_t cxt;
    pvr_poly_hdr_t hdr;
    uint32_t      *in_effect = g_pt ? &g_pt_state : &g_state;
    const int      list = g_pt ? PVR_LIST_PT_POLY : PVR_LIST_TR_POLY;

    ensure_scene();
    if (state == *in_effect) return;
    if (t != NULL) {
        pvr_poly_cxt_txr(&cxt, list, t->format, t->width, t->height, t->pixels,
                         g_linear ? PVR_FILTER_BILINEAR : PVR_FILTER_NEAREST);
        cxt.txr.env = PVR_TXRENV_MODULATEALPHA;   /* texture times vertex colour */
        cxt.txr.uv_clamp = g_wrap ? PVR_UVCLAMP_NONE : PVR_UVCLAMP_UV;
    } else {
        pvr_poly_cxt_col(&cxt, list);
    }
    switch (g_blend) {
    case MGRT_BLEND_OPAQUE:           cxt.blend.src = PVR_BLEND_ONE;      cxt.blend.dst = PVR_BLEND_ZERO; break;
    case MGRT_BLEND_ADDITIVE:         cxt.blend.src = PVR_BLEND_SRCALPHA; cxt.blend.dst = PVR_BLEND_ONE; break;
    case MGRT_BLEND_NONPREMULTIPLIED: cxt.blend.src = PVR_BLEND_SRCALPHA; cxt.blend.dst = PVR_BLEND_INVSRCALPHA; break;
    default:                        cxt.blend.src = PVR_BLEND_ONE;      cxt.blend.dst = PVR_BLEND_INVSRCALPHA; break;
    }
    if ((mode & MODE_MODULATE) != 0) {
        /* source * destination + destination * source: the PVR's "other colour" factor is
         * the destination for src and the source for dst (KallistiOS names both DESTCOLOR) */
        cxt.blend.src = PVR_BLEND_DESTCOLOR;
        cxt.blend.dst = PVR_BLEND_DESTCOLOR;
    }
    cxt.gen.culling = PVR_CULLING_NONE;   /* the core culls */
    cxt.depth.comparison = PVR_DEPTHCMP_ALWAYS;
    cxt.depth.write = PVR_DEPTHWRITE_DISABLE;
    if ((mode & MODE_3D) != 0) {
        const int depth = (int)(mode & 3u);
        /* depth is 1/w on the PVR (larger is nearer): XNA's LessEqual is GEqual here */
        cxt.depth.comparison = depth != MGRT_DEPTH_NONE ? PVR_DEPTHCMP_GEQUAL : PVR_DEPTHCMP_ALWAYS;
        cxt.depth.write = depth == MGRT_DEPTH_WRITE ? PVR_DEPTHWRITE_ENABLE : PVR_DEPTHWRITE_DISABLE;
        cxt.gen.specular = (mode & (MODE_SPECULAR | MODE_FOG)) != 0;
        cxt.gen.fog_type = (mode & MODE_FOG) != 0 ? PVR_FOG_VERTEX : PVR_FOG_DISABLE;
    }
    pvr_poly_compile(&hdr, &cxt);
    emit(&hdr, sizeof(hdr));
    *in_effect = state;
}

void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba)
{
    /* As a strip: top left, top right, bottom left, bottom right. */
    static const int order[4] = { 0, 1, 3, 2 };
    const uint32_t   argb = (rgba >> 8) | (rgba << 24);
    pvr_vertex_t     v;
    int              i;
    float            cxy[8], cuv[8];

    if (g_clipping &&
        ((xy[1] == xy[3] && xy[5] == xy[7] && xy[0] == xy[6] && xy[2] == xy[4]) ||
         (xy[0] == xy[2] && xy[4] == xy[6] && xy[1] == xy[7] && xy[3] == xy[5]))) {
        if (!clip_quad(xy, uv, cxy, cuv)) return;
        xy = cxy;
        uv = cuv;
    }
    begin_poly(texture, MODE_2D);
    for (i = 0; i < 4; i++) {
        const int c = order[i];
        v.flags = i == 3 ? PVR_CMD_VERTEX_EOL : PVR_CMD_VERTEX;
        v.x = xy[c * 2];
        v.y = xy[c * 2 + 1];
        v.z = 1.0f;
        v.u = uv[c * 2];
        v.v = uv[c * 2 + 1];
        v.argb = argb;
        v.oargb = 0;
        emit(&v, sizeof(v));
    }
}

/* --- 3D ------------------------------------------------------------------------------
 * The core hands clip-space triangles (XNA: visible for -w <= x, y <= w, 0 <= z <= w). They
 * are clipped here against the six planes (the PVR has no clipping of its own, and a vertex
 * behind the eye cannot be projected), projected into the viewport with 1/w as the depth, and
 * drawn in the translucent list in call order with them 2D quads. Gouraud colours; specular
 * as the offset colour (added after the texture, as BasicEffect); fog as the PVR's vertex fog
 * (the factor in the offset alpha, one fog colour per frame: the last set). Lines become
 * quads one pixel wide. */

typedef struct {
    float c[4];        /* x, y, z, w */
    float u, v;
    float d[4];        /* diffuse */
    float s[4];        /* specular rgb, fog */
} ClipVertex;

static void to_clip(const MgrtVertex3D *in, ClipVertex *out)
{
    out->c[0] = in->x; out->c[1] = in->y; out->c[2] = in->z; out->c[3] = in->w;
    out->u = in->u; out->v = in->v;
    memcpy(out->d, in->diffuse, sizeof(out->d));
    out->s[0] = in->specular[0]; out->s[1] = in->specular[1]; out->s[2] = in->specular[2];
    out->s[3] = in->fog;
}

/* distance to plane i (inside >= 0): -x+w, x+w, -y+w, y+w, z, w-z */
static float plane_distance(const ClipVertex *v, int plane)
{
    switch (plane) {
    case 0:  return v->c[3] - v->c[0];
    case 1:  return v->c[3] + v->c[0];
    case 2:  return v->c[3] - v->c[1];
    case 3:  return v->c[3] + v->c[1];
    case 4:  return v->c[2];
    default: return v->c[3] - v->c[2];
    }
}

static void lerp_vertex(const ClipVertex *a, const ClipVertex *b, float t, ClipVertex *o)
{
    int i;
    for (i = 0; i < 4; i++) {
        o->c[i] = a->c[i] + (b->c[i] - a->c[i]) * t;
        o->d[i] = a->d[i] + (b->d[i] - a->d[i]) * t;
        o->s[i] = a->s[i] + (b->s[i] - a->s[i]) * t;
    }
    o->u = a->u + (b->u - a->u) * t;
    o->v = a->v + (b->v - a->v) * t;
}

/* Sutherland-Hodgman over the planes the polygon crosses. Returns the vertex count. */
static int clip_polygon(ClipVertex *poly, int n, ClipVertex *scratch)
{
    int plane, i;
    for (plane = 0; plane < 6 && n > 0; plane++) {
        int out = 0, inside = 0;
        for (i = 0; i < n; i++) if (plane_distance(&poly[i], plane) >= 0.0f) inside++;
        if (inside == n) continue;
        if (inside == 0) return 0;
        for (i = 0; i < n; i++) {
            const ClipVertex *a = &poly[i], *b = &poly[(i + 1) % n];
            const float da = plane_distance(a, plane), db = plane_distance(b, plane);
            if (da >= 0.0f) scratch[out++] = *a;
            if ((da >= 0.0f) != (db >= 0.0f)) lerp_vertex(a, b, da / (da - db), &scratch[out++]);
        }
        memcpy(poly, scratch, sizeof(ClipVertex) * (size_t)out);
        n = out;
    }
    return n;
}

static uint32_t to_argb(const float *c, float a)
{
    const float r = shz_saturatef(c[0]);
    const float g = shz_saturatef(c[1]);
    const float b = shz_saturatef(c[2]);
    const float al = shz_saturatef(a);
    return ((uint32_t)(al * 255.0f + 0.5f) << 24) | ((uint32_t)(r * 255.0f + 0.5f) << 16) |
           ((uint32_t)(g * 255.0f + 0.5f) << 8) | (uint32_t)(b * 255.0f + 0.5f);
}

static uint32_t g_white = MGRT_NONE32;
static bool     textured_white;   /* this draw uses the white texture: one texel for all */

static void submit_vertex(const ClipVertex *cv, const MgrtState3D *st, bool last, float dx, float dy)
{
    pvr_vertex_t v;
    const float  iw = shz_invf_fsrra(cv->c[3]);   /* w > 0 after clipping */
    v.flags = last ? PVR_CMD_VERTEX_EOL : PVR_CMD_VERTEX;
    v.x = st->viewport[0] + (cv->c[0] * iw + 1.0f) * 0.5f * st->viewport[2] + dx;
    v.y = st->viewport[1] + (1.0f - cv->c[1] * iw) * 0.5f * st->viewport[3] + dy;
    v.z = iw;
    v.u = textured_white ? 0.5f : cv->u;
    v.v = textured_white ? 0.5f : cv->v;
    v.argb = to_argb(cv->d, cv->d[3]);
    /* offset: specular rgb (BasicEffect adds specular * alpha), fog factor in alpha */
    {
        float spec[3] = { cv->s[0] * cv->d[3], cv->s[1] * cv->d[3], cv->s[2] * cv->d[3] };
        v.oargb = to_argb(spec, cv->s[3]);
    }
    emit(&v, sizeof(v));
}

/* 8x8 white (ARGB4444), made on first use. */

static uint32_t white_texture(void)
{
    if (g_white == MGRT_NONE32) {
        struct { MgrtTextureAsset head; uint16_t pixels[64]; } w;
        int i;
        memset(&w.head, 0, sizeof(w.head));
        w.head.stored_width = w.head.stored_height = 8;
        w.head.content_width = w.head.content_height = 8;
        w.head.width = w.head.height = 8;
        w.head.format = MGRT_TEX_ARGB4444;
        for (i = 0; i < 64; i++) w.pixels[i] = 0xFFFFu;
        g_white = mgrt_gfx_texture_load(&w.head);
    }
    return g_white;
}

/* Outcode of a clip-space vertex: a bit per plane it lies outside of. */
static uint32_t outcode(const MgrtVertex3D *v)
{
    uint32_t oc = 0;
    if (v->x > v->w) oc |= 1u;
    if (-v->x > v->w) oc |= 2u;
    if (v->y > v->w) oc |= 4u;
    if (-v->y > v->w) oc |= 8u;
    if (v->z < 0.0f) oc |= 16u;
    if (v->z > v->w) oc |= 32u;
    return oc;
}

/* Per vertex of the draw: its outcode and, when inside, the PVR vertex (projected once). */
static pvr_vertex_t *g_proj;
static uint8_t      *g_oc;
static int           g_proj_cap;

static void draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                    const uint32_t *indices, int count, const MgrtState3D *state);
static bool g_modulate;   /* DualTextureEffect's second pass */

/* No cube maps on the PVR (MgrtTextureCaps.cube_maps is false): never called. */
uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba) { (void)size; (void)rgba; return MGRT_NONE32; }
void     mgrt_gfx_cube_unload(uint32_t cube) { (void)cube; }

/* EnvironmentMapEffect with the core's sphere map: the first pass draws the surface times
 * (1 - amount), a second one adds the sphere map times amount at the same depth (rgb =
 * lerp(surface, env * alpha, amount) per vertex). The fog of the first pass fades the second;
 * EnvironmentMapSpecular is left out. */
static MgrtVertex3D *g_env_verts;
static int           g_env_cap;

static bool env_vertices(int vertex_count)
{
    if (vertex_count <= g_env_cap) return true;
    free(g_env_verts);
    g_env_verts = (MgrtVertex3D *)malloc(sizeof(MgrtVertex3D) * (size_t)vertex_count);
    g_env_cap = g_env_verts != NULL ? vertex_count : 0;
    return g_env_verts != NULL;
}

/* The core shades every vertex here. */
bool mgrt_gfx_draw_3d_direct(const MgrtDraw3D *draw, const MgrtState3D *state)
{
    (void)draw; (void)state;
    return false;
}

void mgrt_gfx_draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                      const uint32_t *indices, int count, const MgrtState3D *state)
{
    const bool env = state->env_map != MGRT_NONE32 && !state->env_is_cube && state->env_map < MAX_TEXTURES &&
                     g_textures[state->env_map].pixels != NULL && env_vertices(vertex_count);
    if (env) {
        int i, k;
        for (i = 0; i < vertex_count; i++) {
            g_env_verts[i] = v[i];
            for (k = 0; k < 3; k++) g_env_verts[i].diffuse[k] *= 1.0f - v[i].env[3];
        }
        draw_3d(primitive, texture, g_env_verts, vertex_count, indices, count, state);
        g_pt = false;
        {
            MgrtState3D s2 = *state;
            const int   blend = g_blend;
            const bool  linear = g_linear, wrap = g_wrap;
            for (i = 0; i < vertex_count; i++) {
                const float amount = v[i].env[3] * v[i].diffuse[3] * (1.0f - v[i].fog);
                g_env_verts[i] = v[i];
                mgrt_env_sphere_uv(v[i].env, &g_env_verts[i].u, &g_env_verts[i].v);
                g_env_verts[i].diffuse[0] = g_env_verts[i].diffuse[1] = g_env_verts[i].diffuse[2] = amount;
                g_env_verts[i].diffuse[3] = 1.0f;
                g_env_verts[i].specular[0] = g_env_verts[i].specular[1] = g_env_verts[i].specular[2] = 0.0f;
                g_env_verts[i].fog = 0.0f;
            }
            s2.alpha_mode = MGRT_ALPHA_TEST_NONE;
            s2.texture2 = MGRT_NONE32;
            s2.env_map = MGRT_NONE32;
            if (s2.depth == MGRT_DEPTH_WRITE) s2.depth = MGRT_DEPTH_READ;
            g_blend = MGRT_BLEND_ADDITIVE;   /* SourceAlpha, One with alpha 1: added */
            g_linear = true;
            g_wrap = false;
            draw_3d(primitive, state->env_map, g_env_verts, vertex_count, indices, count, &s2);
            g_blend = blend;
            g_linear = linear;
            g_wrap = wrap;
        }
        return;
    }
    draw_3d(primitive, texture, v, vertex_count, indices, count, state);
    g_pt = false;   /* quads and other draws go to the translucent list */
    if (state->texture2 < MAX_TEXTURES && g_textures[state->texture2].pixels != NULL) {
        /* DualTextureEffect: the second texture as a second pass over the first, at the same
         * depth (no depth write), blended 2 * texture2 * what the first pass drew. Fog has
         * already been applied by the first pass. */
        static MgrtVertex3D *second;
        static int           second_cap;
        MgrtState3D          s2 = *state;
        const bool           linear = g_linear, wrap = g_wrap;
        int                  i;
        if (vertex_count > second_cap) {
            free(second);
            second = (MgrtVertex3D *)malloc(sizeof(MgrtVertex3D) * (size_t)vertex_count);
            second_cap = second != NULL ? vertex_count : 0;
            if (second == NULL) return;
        }
        for (i = 0; i < vertex_count; i++) {
            second[i] = v[i];
            second[i].u = v[i].u2;
            second[i].v = v[i].v2;
            second[i].diffuse[0] = second[i].diffuse[1] = second[i].diffuse[2] = second[i].diffuse[3] = 1.0f;
            second[i].specular[0] = second[i].specular[1] = second[i].specular[2] = 0.0f;
            second[i].fog = 0.0f;
        }
        s2.alpha_mode = MGRT_ALPHA_TEST_NONE;
        s2.texture2 = MGRT_NONE32;
        if (s2.depth == MGRT_DEPTH_WRITE) s2.depth = MGRT_DEPTH_READ;
        g_linear = state->linear2;
        g_wrap = state->wrap2;
        g_modulate = true;
        draw_3d(primitive, state->texture2, second, vertex_count, indices, count, &s2);
        g_modulate = false;
        g_linear = linear;
        g_wrap = wrap;
    }
}

static void draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                    const uint32_t *indices, int count, const MgrtState3D *state)
{
    ClipVertex poly[16], scratch[16];
    uint32_t   mode = MODE_3D | (uint32_t)state->depth | (g_modulate ? MODE_MODULATE : 0u);
    bool       fog = false, specular = false;
    int        i, k, n;

    textured_white = false;
    g_pt = false;
    if (state->alpha_mode == MGRT_ALPHA_TEST_LESS && state->alpha_test[2] < 0.0f) {
        /* keeps a >= test[0] (Greater, GreaterEqual): the punch-through list */
        float ref = state->alpha_test[0] * 255.0f;
        int   r = (int)ref;
        if ((float)r < ref) r++;   /* ceil: the smallest 8-bit alpha that passes */
        PVR_SET(0x011C, (uint32_t)(r < 0 ? 0 : r > 255 ? 255 : r));   /* PT_ALPHA_REF: one per frame, the last set wins */
        g_pt = true;
    } else if (state->alpha_mode != MGRT_ALPHA_TEST_NONE) {
        static bool warned;
        if (!warned) printf("mgrt: AlphaTestEffect with Less, LessEqual, Equal or NotEqual is drawn without the test on the Dreamcast\n");
        warned = true;
    }
    for (i = 0; i < vertex_count; i++) {
        if (v[i].fog > 0.0f) fog = true;
        if (v[i].specular[0] > 0.0f || v[i].specular[1] > 0.0f || v[i].specular[2] > 0.0f) specular = true;
    }
    if (fog) {
        mode |= MODE_FOG;
        /* FOG_COL_VERT (KallistiOS' pvr_fog_vertex_color is not implemented): 0x00RRGGBB */
        PVR_SET(PVR_FOG_VERTEX_COLOR, to_argb(state->fog_color, 0.0f) & 0x00FFFFFFu);
    }
    if (specular) mode |= MODE_SPECULAR;
    /* The PVR applies the offset colour (specular, vertex fog) to textured polygons only:
     * untextured ones get a white texture (texture * colour = colour). */
    if ((fog || specular) && (texture >= MAX_TEXTURES || g_textures[texture].pixels == NULL)) {
        texture = white_texture();
        textured_white = true;
    }
    begin_poly(texture, mode);

    if (primitive == MGRT_PRIM_LINES) {
        for (i = 0; i + 1 < count; i += 2) {
            float x0, y0, x1, y1, nx, ny, len;
            to_clip(&v[indices[i]], &poly[0]);
            to_clip(&v[indices[i + 1]], &poly[1]);
            /* clip the segment as a degenerate polygon */
            n = clip_polygon(poly, 2, scratch);
            if (n < 2) continue;
            x0 = poly[0].c[0] / poly[0].c[3] * state->viewport[2] * 0.5f;
            y0 = -poly[0].c[1] / poly[0].c[3] * state->viewport[3] * 0.5f;
            x1 = poly[1].c[0] / poly[1].c[3] * state->viewport[2] * 0.5f;
            y1 = -poly[1].c[1] / poly[1].c[3] * state->viewport[3] * 0.5f;
            nx = y0 - y1;
            ny = x1 - x0;
            len = nx * nx + ny * ny;
            if (len <= 0.0f) continue;
            len = shz_inv_sqrtf_fsrra(len) * 0.5f;   /* half a pixel each side */
            nx *= len;
            ny *= len;
            submit_vertex(&poly[0], state, false, -nx, -ny);
            submit_vertex(&poly[0], state, false, nx, ny);
            submit_vertex(&poly[1], state, false, -nx, -ny);
            submit_vertex(&poly[1], state, true, nx, ny);
        }
        return;
    }

    /* each vertex: outcode, and projected when inside */
    if (vertex_count > g_proj_cap) {
        free(g_proj);
        free(g_oc);
        g_proj = (pvr_vertex_t *)memalign(32, sizeof(pvr_vertex_t) * (size_t)vertex_count);
        g_oc = (uint8_t *)malloc((size_t)vertex_count);
        g_proj_cap = g_proj != NULL && g_oc != NULL ? vertex_count : 0;
        if (g_proj_cap == 0) return;
    }
#ifdef MGRT_PROFILE_DETAIL
    const uint64_t tp = timer_us_gettime64();
#endif
    {
        const float sx = state->viewport[2] * 0.5f, sy = state->viewport[3] * 0.5f;
        const float cx = state->viewport[0] + sx, cy = state->viewport[1] + sy;
        for (i = 0; i < vertex_count; i++) {
            const MgrtVertex3D *in = &v[i];
            pvr_vertex_t       *o = &g_proj[i];
            g_oc[i] = (uint8_t)outcode(in);
            if (g_oc[i] != 0) continue;
            {
                const float iw = shz_invf_fsrra(in->w);   /* inside: w > 0 */
                float spec[3] = { in->specular[0] * in->diffuse[3], in->specular[1] * in->diffuse[3], in->specular[2] * in->diffuse[3] };
                o->x = cx + in->x * iw * sx;
                o->y = cy - in->y * iw * sy;
                o->z = iw;
                o->u = textured_white ? 0.5f : in->u;
                o->v = textured_white ? 0.5f : in->v;
                o->argb = to_argb(in->diffuse, in->diffuse[3]);
                o->oargb = to_argb(spec, in->fog);
            }
        }
    }

#ifdef MGRT_PROFILE_DETAIL
    mgrt_profile_add(MGRT_PROF_X2, timer_us_gettime64() - tp);
#endif
    for (i = 0; i + 2 < count; i += 3) {
        const uint32_t a = indices[i], b = indices[i + 1], c = indices[i + 2];
        if ((g_oc[a] | g_oc[b] | g_oc[c]) == 0) {
            /* inside: the projected vertices straight to the TA */
            const uint32_t tri[3] = { a, b, c };
            for (k = 0; k < 3; k++) {
                if (g_pt || (g_buffering && g_cur_target == MGRT_NONE32)) {
                    pvr_vertex_t v = g_proj[tri[k]];
                    v.flags = k == 2 ? PVR_CMD_VERTEX_EOL : PVR_CMD_VERTEX;
                    emit(&v, sizeof(v));
                    continue;
                }
                {
                    pvr_vertex_t *d = (pvr_vertex_t *)pvr_dr_target();
                    *d = g_proj[tri[k]];
                    d->flags = k == 2 ? PVR_CMD_VERTEX_EOL : PVR_CMD_VERTEX;
                    pvr_dr_commit(d);
                }
            }
            continue;
        }
        if ((g_oc[a] & g_oc[b] & g_oc[c]) != 0) continue;   /* all outside one plane */
        to_clip(&v[a], &poly[0]);
        to_clip(&v[b], &poly[1]);
        to_clip(&v[c], &poly[2]);
        n = clip_polygon(poly, 3, scratch);
        if (n < 3) continue;
        /* the convex polygon as a strip: 0, 1, n-1, 2, n-2, ... */
        {
            int lo = 1, hi = n - 1, emitted = 1;
            submit_vertex(&poly[0], state, false, 0, 0);
            while (lo <= hi) {
                submit_vertex(&poly[lo], state, ++emitted == n, 0, 0);
                lo++;
                if (lo > hi) break;
                submit_vertex(&poly[hi], state, ++emitted == n, 0, 0);
                hi--;
            }
        }
    }
}
