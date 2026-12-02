/* Wii graphics on GX, through libogc (adapted from the Godot Retro Runtime's wii_gx.c).
 *
 * The picture is drawn into the chip's own buffer (the EFB) and copied out to the frame that
 * goes to the television when the frame ends; the screen is the EFB's size (640 x 480 with a
 * 60 Hz television, 640 x 528 with PAL at 50 Hz), and the core's scaling layer fits the game's
 * back buffer into it. A Wii set to a wide television stretches every picture to 16:9: there
 * the screen is reported 4/3 as wide (853 x 480) and drawn squeezed into the EFB, so the game
 * keeps its shape (the core puts bars at the sides of a 4:3 game). Quads arrive in screen
 * pixels and are handed over one after the other (GX takes vertices as values through its
 * FIFO).
 *
 * Textures arrive as RGBA8 rows (the baker's format) and are rearranged into GX's 4x4 tiles
 * (GX_TF_RGBA8; RGB565 and RGB5A3 for 16-bit ones) in new memory: GX reads them by itself,
 * from main memory, while the CPU goes on, so memory a draw of this frame may still read is
 * freed when the frame is done.
 *
 * 3D: the core hands clip-space vertices (x, y, z, w; visible for -w <= x, y <= w and
 * 0 <= z <= w). GX takes three coordinates and a projection of its own form (w = -z for a
 * perspective one), so a draw goes in as (x, y, -w), with a projection that rebuilds z: for a
 * perspective projection z is an affine function of w (z = a w + b), found from the draw's
 * vertices, as on the PSP; an orthographic one (w = 1 throughout) goes in as (x, y, z). GX
 * clips and divides itself and corrects the texture perspective. What MonoGame's pixel shaders
 * do after the texture is done by TEV stages in the same draw: the second texture of
 * DualTextureEffect (2 * t1 * t2), the environment sphere map (lerp to it by the amount, plus
 * its specular), the specular colour (added, times the alpha) and fog (toward the fog colour
 * times the alpha). Colours are 8 bits per channel: a lit colour above 1 is cut.
 *
 * Render targets: the EFB is the only thing GX draws into. A target is a texture; while it is
 * drawn into, its pixels are in the EFB (in RGBA6, the format with alpha) and they are copied
 * into it when another target or the screen is drawn into next. The screen's pixels are copied
 * aside meanwhile and drawn back afterwards (colours only; its depth is cleared). */
#include <malloc.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <gccore.h>

#include "../../core/mgrt_core.h"
#include "../../core/mgrt_platform.h"
#include "wii_gfx.h"

#define MAX_TEXTURES 512
#define FIFO_SIZE    (512 * 1024)
#define MAX_SIDE     1024

typedef struct {
    void    *pixels;       /* NULL: free slot */
    uint32_t size;         /* bytes */
    uint16_t width, height;
    uint8_t  format;       /* GX_TF_RGBA8, GX_TF_RGB565 or GX_TF_RGB5A3 */
    bool     target;
    bool     pow2;         /* may repeat */
    GXTexObj object;
} Texture;

static GXRModeObj *g_mode;
static void       *g_xfb[2];
static int         g_xfb_next;
static void       *g_fifo;
static int         g_screen_w = 640, g_screen_h = 480;   /* what the core sees */
static int         g_efb_w = 640;                        /* the EFB's width */

static Texture g_textures[MAX_TEXTURES];

static int      g_blend = MGRT_BLEND_ALPHA;
static bool     g_linear = true, g_wrap;
static bool     g_in_frame;
static uint32_t g_target = MGRT_NONE32;   /* what is drawn into: a target, or the screen */
static int      g_cur_w = 640, g_cur_h = 480;
static float    g_sx = 1.0f;                 /* EFB pixels per pixel of what is drawn into */
static int      g_clip[4];                /* x, y, w, h of the clip rectangle */
static uint32_t g_state = 0xFFFFFFFFu;    /* the 2D state set (see apply_2d), 0xFFFFFFFF: unknown */
static int      g_mode_3d = -1;           /* vertex format and projection: 0 quads, 1 3D, -1 unknown */

/* the screen's pixels while a target is drawn into */
static void *g_saved;
static bool  g_saved_valid;

/* --- memory a draw of this frame may still read ------------------------------------------- */

#define MAX_RETIRED 128
static void *g_retired[MAX_RETIRED];
static int   g_retired_count;

static void retire(void *pixels)
{
    if (!g_in_frame) { free(pixels); return; }
    if (g_retired_count == MAX_RETIRED) {   /* full: wait for what was drawn so far */
        GX_DrawDone();
        while (g_retired_count > 0) free(g_retired[--g_retired_count]);
    }
    g_retired[g_retired_count++] = pixels;
}

/* --- start --------------------------------------------------------------------------------- */

static void copy_filter_display(void)
{
    GX_SetCopyFilter(g_mode->aa, g_mode->sample_pattern, GX_TRUE, g_mode->vfilter);
}

static void copy_filter_none(void)
{
    GX_SetCopyFilter(GX_FALSE, NULL, GX_FALSE, NULL);
}

bool wii_gfx_init(void)
{
    const GXColor black = { 0, 0, 0, 255 };
    f32           scale;
    u32           lines;

    VIDEO_Init();
    g_mode = VIDEO_GetPreferredMode(NULL);
    g_xfb[0] = MEM_K0_TO_K1(SYS_AllocateFramebuffer(g_mode));
    g_xfb[1] = MEM_K0_TO_K1(SYS_AllocateFramebuffer(g_mode));
    VIDEO_Configure(g_mode);
    VIDEO_ClearFrameBuffer(g_mode, g_xfb[0], COLOR_BLACK);
    VIDEO_ClearFrameBuffer(g_mode, g_xfb[1], COLOR_BLACK);
    VIDEO_SetNextFramebuffer(g_xfb[0]);
    VIDEO_SetBlack(false);
    VIDEO_Flush();
    VIDEO_WaitVSync();
    if ((g_mode->viTVMode & VI_NON_INTERLACE) != 0) VIDEO_WaitVSync();
    g_efb_w = g_mode->fbWidth;
    g_screen_w = g_efb_w;
    g_screen_h = g_mode->efbHeight;
    if (CONF_GetAspectRatio() == CONF_ASPECT_16_9) g_screen_w = (g_efb_w * 4 + 1) / 3;

    g_fifo = memalign(32, FIFO_SIZE);
    g_saved = memalign(32, (size_t)g_efb_w * (size_t)g_screen_h * 4u);
    if (g_fifo == NULL || g_saved == NULL) {
        mgrt_plat_log("mgrt: no memory for the graphics\n");
        return false;
    }
    memset(g_fifo, 0, FIFO_SIZE);
    GX_Init(g_fifo, FIFO_SIZE);
    GX_SetCopyClear(black, GX_MAX_Z24);
    scale = GX_GetYScaleFactor(g_mode->efbHeight, g_mode->xfbHeight);
    lines = GX_SetDispCopyYScale(scale);
    GX_SetDispCopySrc(0, 0, g_mode->fbWidth, g_mode->efbHeight);
    GX_SetDispCopyDst(g_mode->fbWidth, (u16)lines);
    copy_filter_display();
    GX_SetFieldMode(g_mode->field_rendering, g_mode->viHeight == 2 * g_mode->xfbHeight ? GX_ENABLE : GX_DISABLE);
    GX_SetPixelFmt(GX_PF_RGB8_Z24, GX_ZC_LINEAR);
    GX_SetDispCopyGamma(GX_GM_1_0);
    GX_SetClipMode(GX_CLIP_ENABLE);
    GX_SetCullMode(GX_CULL_NONE);   /* the core culls */

    /* format 0, the quads: position, colour, texture coordinates */
    GX_SetVtxAttrFmt(GX_VTXFMT0, GX_VA_POS, GX_POS_XYZ, GX_F32, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT0, GX_VA_CLR0, GX_CLR_RGBA, GX_RGBA8, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT0, GX_VA_TEX0, GX_TEX_ST, GX_F32, 0);
    /* format 1, 3D: position, diffuse, specular and fog, two texture coordinates */
    GX_SetVtxAttrFmt(GX_VTXFMT1, GX_VA_POS, GX_POS_XYZ, GX_F32, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT1, GX_VA_CLR0, GX_CLR_RGBA, GX_RGBA8, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT1, GX_VA_CLR1, GX_CLR_RGBA, GX_RGBA8, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT1, GX_VA_TEX0, GX_TEX_ST, GX_F32, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT1, GX_VA_TEX1, GX_TEX_ST, GX_F32, 0);

    /* format 2, 3D in hardware: the game's position, normal, colour, texture coordinates */
    GX_SetVtxAttrFmt(GX_VTXFMT2, GX_VA_POS, GX_POS_XYZ, GX_F32, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT2, GX_VA_NRM, GX_NRM_XYZ, GX_F32, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT2, GX_VA_CLR0, GX_CLR_RGBA, GX_RGBA8, 0);
    GX_SetVtxAttrFmt(GX_VTXFMT2, GX_VA_TEX0, GX_TEX_ST, GX_F32, 0);

    /* the vertex colours as they are: the lighting is done by the core */
    GX_SetChanCtrl(GX_COLOR0A0, GX_DISABLE, GX_SRC_VTX, GX_SRC_VTX, GX_LIGHTNULL, GX_DF_NONE, GX_AF_NONE);
    GX_SetChanCtrl(GX_COLOR1A1, GX_DISABLE, GX_SRC_VTX, GX_SRC_VTX, GX_LIGHTNULL, GX_DF_NONE, GX_AF_NONE);
    GX_SetTexCoordGen(GX_TEXCOORD0, GX_TG_MTX2x4, GX_TG_TEX0, GX_IDENTITY);
    GX_SetTexCoordGen(GX_TEXCOORD1, GX_TG_MTX2x4, GX_TG_TEX1, GX_IDENTITY);
    GX_SetCurrentMtx(GX_PNMTX0);
    GX_SetColorUpdate(GX_TRUE);
    GX_SetAlphaUpdate(GX_FALSE);
    GX_SetLineWidth(6, GX_TO_ZERO);   /* one pixel (sixths) */
    GX_InvVtxCache();
    GX_InvalidateTexAll();

    GX_CopyDisp(g_xfb[1], GX_TRUE);   /* the first frame starts on a cleared buffer */
    GX_DrawDone();
    return true;
}

void wii_gfx_shutdown(void)
{
    GX_AbortFrame();
    GX_Flush();
    VIDEO_SetBlack(true);
    VIDEO_Flush();
    VIDEO_WaitVSync();
}

void mgrt_gfx_screen_size(int *width, int *height)
{
    *width = g_screen_w;
    *height = g_screen_h;
}

/* --- tiles ---------------------------------------------------------------------------------- */

/* RGBA8 rows into GX_TF_RGBA8: 4x4 tiles, each the A, R pairs of its 16 pixels, then G, B. */
static void tile_rgba8(uint8_t *out, const uint8_t *in, uint32_t w, uint32_t h)
{
    uint32_t bx, by, y, x;
    for (by = 0; by < h; by += 4)
        for (bx = 0; bx < w; bx += 4) {
            uint8_t *ar = out, *gb = out + 32;
            for (y = 0; y < 4; y++)
                for (x = 0; x < 4; x++) {
                    const uint8_t *p = in + ((by + y) * w + bx + x) * 4u;
                    *ar++ = p[3]; *ar++ = p[0];
                    *gb++ = p[1]; *gb++ = p[2];
                }
            out += 64;
        }
}

static void untile_rgba8(uint8_t *out, const uint8_t *in, uint32_t w, uint32_t h, uint32_t out_w, uint32_t out_h)
{
    uint32_t bx, by, y, x;
    for (by = 0; by < h; by += 4)
        for (bx = 0; bx < w; bx += 4) {
            const uint8_t *ar = in, *gb = in + 32;
            for (y = 0; y < 4; y++)
                for (x = 0; x < 4; x++, ar += 2, gb += 2) {
                    if (bx + x >= out_w || by + y >= out_h) continue;
                    uint8_t *p = out + ((by + y) * out_w + bx + x) * 4u;
                    p[3] = ar[0]; p[0] = ar[1]; p[1] = gb[0]; p[2] = gb[1];
                }
            in += 64;
        }
}

/* 16-bit pixels (red in the high bits, the CPU's byte order) into 4x4 tiles of GX_TF_RGB565
 * (the same bits) or GX_TF_RGB5A3 (opaque: 1 r5 g5 b5, else 0 a3 r4 g4 b4). */
static void tile_16(uint16_t *out, const uint16_t *in, uint32_t w, uint32_t h, int format)
{
    uint32_t bx, by, y, x;
    for (by = 0; by < h; by += 4)
        for (bx = 0; bx < w; bx += 4)
            for (y = 0; y < 4; y++)
                for (x = 0; x < 4; x++) {
                    const uint16_t v = in[(by + y) * w + bx + x];
                    uint16_t       o = v;
                    if (format == MGRT_TEX_ARGB1555) {
                        o = (v & 0x8000u) ? (uint16_t)(0x8000u | (v & 0x7FFFu))
                                          : (uint16_t)(((v >> 11) & 0xFu) << 8 | ((v >> 6) & 0xFu) << 4 | ((v >> 1) & 0xFu));
                    } else if (format == MGRT_TEX_ARGB4444) {
                        const uint32_t a = v >> 12;
                        o = a == 15 ? (uint16_t)(0x8000u | ((v >> 8) & 15u) << 11 | ((v >> 4) & 15u) << 6 | (v & 15u) << 1)
                                    : (uint16_t)((a >> 1) << 12 | (v & 0x0FFFu));
                    }
                    *out++ = o;
                }
}

/* --- state ---------------------------------------------------------------------------------- */

void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap)
{
    g_blend = blend;
    g_linear = linear_filter;
    g_wrap = wrap;
}

static void set_blend(int blend)
{
    switch (blend) {
    case MGRT_BLEND_OPAQUE:           GX_SetBlendMode(GX_BM_NONE, GX_BL_ONE, GX_BL_ZERO, GX_LO_CLEAR); break;
    case MGRT_BLEND_ADDITIVE:         GX_SetBlendMode(GX_BM_BLEND, GX_BL_SRCALPHA, GX_BL_ONE, GX_LO_CLEAR); break;
    case MGRT_BLEND_NONPREMULTIPLIED: GX_SetBlendMode(GX_BM_BLEND, GX_BL_SRCALPHA, GX_BL_INVSRCALPHA, GX_LO_CLEAR); break;
    default:                          GX_SetBlendMode(GX_BM_BLEND, GX_BL_ONE, GX_BL_INVSRCALPHA, GX_LO_CLEAR); break;
    }
}

static Texture *texture_of(uint32_t handle)
{
    return handle < MAX_TEXTURES && g_textures[handle].pixels != NULL ? &g_textures[handle] : NULL;
}

static void bind(Texture *t, int map, bool linear, bool wrap)
{
    const u8 mode = wrap && t->pow2 ? GX_REPEAT : GX_CLAMP;
    GX_InitTexObjWrapMode(&t->object, mode, mode);
    GX_InitTexObjFilterMode(&t->object, linear ? GX_LINEAR : GX_NEAR, linear ? GX_LINEAR : GX_NEAR);
    GX_LoadTexObj(&t->object, (u8)map);
}

/* Quads: screen pixels of what is drawn into, y down, colour times the texture. */
static void enter_2d(void)
{
    Mtx44 projection;
    Mtx   identity;
    if (g_mode_3d == 0) return;
    GX_ClearVtxDesc();
    GX_SetVtxDesc(GX_VA_POS, GX_DIRECT);
    GX_SetVtxDesc(GX_VA_CLR0, GX_DIRECT);
    GX_SetVtxDesc(GX_VA_TEX0, GX_DIRECT);
    guOrtho(projection, 0.0f, (f32)g_cur_h, 0.0f, (f32)g_cur_w, 0.0f, 1.0f);
    GX_LoadProjectionMtx(projection, GX_ORTHOGRAPHIC);
    guMtxIdentity(identity);
    GX_LoadPosMtxImm(identity, GX_PNMTX0);
    GX_SetViewport(0.0f, 0.0f, (f32)g_cur_w * g_sx, (f32)g_cur_h, 0.0f, 1.0f);
    GX_SetNumChans(1);
    GX_SetNumTexGens(1);
    GX_SetNumTevStages(1);
    GX_SetZMode(GX_FALSE, GX_ALWAYS, GX_FALSE);
    GX_SetAlphaCompare(GX_ALWAYS, 0, GX_AOP_AND, GX_ALWAYS, 0);
    GX_SetZCompLoc(GX_TRUE);
    g_mode_3d = 0;
    g_state = 0xFFFFFFFFu;
}

/* The quads' state: texture (+1, 0 none), blend, filter, wrap. */
static void apply_2d(uint32_t texture)
{
    Texture       *t = texture_of(texture);
    const uint32_t state = (t != NULL ? texture + 1u : 0u) | ((uint32_t)g_blend << 16) | (g_linear ? 1u << 20 : 0u) |
                           (g_wrap ? 1u << 21 : 0u);
    enter_2d();
    if (state == g_state) return;
    if (t != NULL) {
        bind(t, GX_TEXMAP0, g_linear, g_wrap);
        GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORD0, GX_TEXMAP0, GX_COLOR0A0);
        GX_SetTevOp(GX_TEVSTAGE0, GX_MODULATE);
    } else {
        GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR0A0);
        GX_SetTevOp(GX_TEVSTAGE0, GX_PASSCLR);
    }
    set_blend(g_blend);
    g_state = state;
}

/* A rectangle of what is drawn into as GX's scissor (in EFB pixels). */
static void scissor_of(int x, int y, int w, int h)
{
    const int x0 = (int)((float)x * g_sx + 0.5f), x1 = (int)((float)(x + w) * g_sx + 0.5f);
    GX_SetScissor((u32)x0, (u32)y, (u32)(x1 - x0), (u32)h);
}

static void set_scissor(int x, int y, int w, int h)
{
    g_clip[0] = x; g_clip[1] = y; g_clip[2] = w; g_clip[3] = h;
    scissor_of(x, y, w, h);
}

void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1)
{
    if (x0 < 0) x0 = 0;
    if (y0 < 0) y0 = 0;
    if (x1 > g_cur_w) x1 = g_cur_w;
    if (y1 > g_cur_h) y1 = g_cur_h;
    if (x1 <= x0 || y1 <= y0) { x0 = y0 = 0; x1 = y1 = 0; }
    set_scissor(x0, y0, x1 - x0, y1 - y0);
}

/* A rectangle of what is drawn into: `rgba` over it, or the texture `t` 1:1 (restoring a
 * target or the screen), replacing what is there and setting the depth to the farthest. */
static void fill(int x0, int y0, int x1, int y1, uint32_t rgba, Texture *t)
{
    const float z = -0.99999f;   /* (the far plane itself is clipped) */
    const float u1 = t != NULL ? (float)(x1 - x0) * g_sx / (float)t->width : 0.0f;
    const float v1 = t != NULL ? (float)(y1 - y0) / (float)t->height : 0.0f;
    enter_2d();
    if (t != NULL) {
        bind(t, GX_TEXMAP0, false, false);
        GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORD0, GX_TEXMAP0, GX_COLOR0A0);
        GX_SetTevOp(GX_TEVSTAGE0, GX_REPLACE);
    } else {
        GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR0A0);
        GX_SetTevOp(GX_TEVSTAGE0, GX_PASSCLR);
    }
    GX_SetBlendMode(GX_BM_NONE, GX_BL_ONE, GX_BL_ZERO, GX_LO_CLEAR);
    GX_SetZMode(GX_TRUE, GX_ALWAYS, GX_TRUE);
    scissor_of(x0, y0, x1 - x0, y1 - y0);
    GX_Begin(GX_QUADS, GX_VTXFMT0, 4);
    GX_Position3f32((f32)x0, (f32)y0, z); GX_Color1u32(rgba); GX_TexCoord2f32(0.0f, 0.0f);
    GX_Position3f32((f32)x1, (f32)y0, z); GX_Color1u32(rgba); GX_TexCoord2f32(u1, 0.0f);
    GX_Position3f32((f32)x1, (f32)y1, z); GX_Color1u32(rgba); GX_TexCoord2f32(u1, v1);
    GX_Position3f32((f32)x0, (f32)y1, z); GX_Color1u32(rgba); GX_TexCoord2f32(0.0f, v1);
    GX_End();
    GX_SetZMode(GX_FALSE, GX_ALWAYS, GX_FALSE);
    scissor_of(g_clip[0], g_clip[1], g_clip[2], g_clip[3]);
    g_state = 0xFFFFFFFFu;
}

/* --- render targets ----------------------------------------------------------------------- */

/* Copies the EFB's top left w x h into an RGBA8 texture's memory. */
static void copy_out(void *dest, int w, int h)
{
    copy_filter_none();
    GX_SetTexCopySrc(0, 0, (u16)w, (u16)h);
    GX_SetTexCopyDst((u16)w, (u16)h, GX_TF_RGBA8, GX_FALSE);
    GX_CopyTex(dest, GX_FALSE);
    GX_PixModeSync();
    copy_filter_display();
    GX_InvalidateTexAll();
}

static void draw_into(uint32_t target)
{
    Texture *t = target < MAX_TEXTURES && g_textures[target].target ? &g_textures[target] : NULL;
    if (t != NULL) {
        GX_SetPixelFmt(GX_PF_RGBA6_Z24, GX_ZC_LINEAR);
        GX_SetAlphaUpdate(GX_TRUE);
        g_cur_w = t->width;
        g_cur_h = t->height;
        g_sx = 1.0f;
        g_target = target;
    } else {
        GX_SetPixelFmt(GX_PF_RGB8_Z24, GX_ZC_LINEAR);
        GX_SetAlphaUpdate(GX_FALSE);
        g_cur_w = g_screen_w;
        g_cur_h = g_screen_h;
        g_sx = (float)g_efb_w / (float)g_screen_w;
        g_target = MGRT_NONE32;
    }
    g_mode_3d = -1;
    enter_2d();
    set_scissor(0, 0, g_cur_w, g_cur_h);
}

static Texture g_saved_texture;

uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h)
{
    /* tiles of 4; the EFB's size at most */
    const uint32_t sw = ((uint32_t)width + 3u) & ~3u, sh = ((uint32_t)height + 3u) & ~3u;
    uint32_t       i;
    if (width <= 0 || height <= 0 || sw > (uint32_t)g_efb_w || sh > (uint32_t)g_screen_h) return MGRT_NONE32;
    for (i = 0; i < MAX_TEXTURES; i++) {
        Texture *t = &g_textures[i];
        if (t->pixels != NULL) continue;
        t->size = sw * sh * 4u;
        t->pixels = memalign(32, t->size);
        if (t->pixels == NULL) {
            mgrt_plat_log("mgrt: no memory for a render target\n");
            return MGRT_NONE32;
        }
        memset(t->pixels, 0, t->size);
        DCFlushRange(t->pixels, t->size);
        t->width = (uint16_t)sw;
        t->height = (uint16_t)sh;
        t->format = GX_TF_RGBA8;
        t->target = true;
        t->pow2 = (sw & (sw - 1)) == 0 && (sh & (sh - 1)) == 0;
        GX_InitTexObj(&t->object, t->pixels, (u16)sw, (u16)sh, GX_TF_RGBA8, GX_CLAMP, GX_CLAMP, GX_FALSE);
        *stored_w = (uint16_t)sw;
        *stored_h = (uint16_t)sh;
        return i;
    }
    mgrt_plat_log("mgrt: too many textures\n");
    return MGRT_NONE32;
}

/* What is in the EFB goes back where it belongs: a target's pixels into its texture, the
 * screen's aside. */
static void put_away(void)
{
    if (g_target != MGRT_NONE32) {
        Texture *t = &g_textures[g_target];
        copy_out(t->pixels, t->width, t->height);
    } else {
        copy_out(g_saved, g_efb_w, g_screen_h);
        g_saved_valid = true;
    }
}

void mgrt_gfx_set_target(uint32_t target)
{
    Texture *t;
    if (!g_in_frame || target == g_target) return;
    put_away();
    draw_into(target);
    if (target != MGRT_NONE32) {
        t = &g_textures[target];
        fill(0, 0, t->width, t->height, 0, t);   /* its pixels so far */
    } else if (g_saved_valid) {
        g_saved_texture.pixels = g_saved;
        g_saved_texture.width = (uint16_t)g_efb_w;
        g_saved_texture.height = (uint16_t)g_screen_h;
        g_saved_texture.pow2 = false;
        GX_InitTexObj(&g_saved_texture.object, g_saved, (u16)g_efb_w, (u16)g_screen_h, GX_TF_RGBA8, GX_CLAMP,
                      GX_CLAMP, GX_FALSE);
        fill(0, 0, g_screen_w, g_screen_h, 0, &g_saved_texture);
        g_saved_valid = false;
    }
}

bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height)
{
    Texture *t = target < MAX_TEXTURES && g_textures[target].target ? &g_textures[target] : NULL;
    if (t == NULL) return false;
    if (g_in_frame && target == g_target) copy_out(t->pixels, t->width, t->height);
    GX_DrawDone();
    DCInvalidateRange(t->pixels, t->size);
    untile_rgba8(rgba, (const uint8_t *)t->pixels, t->width, t->height, (uint32_t)width, (uint32_t)height);
    return true;
}

void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1)
{
    if (x0 < 0) x0 = 0;
    if (y0 < 0) y0 = 0;
    if (x1 > g_cur_w) x1 = g_cur_w;
    if (y1 > g_cur_h) y1 = g_cur_h;
    if (x1 <= x0 || y1 <= y0) return;
    fill(x0, y0, x1, y1, rgba, NULL);   /* Clear ignores the clip rectangle (as MonoGame's) */
}

/* --- frames --------------------------------------------------------------------------------- */

void mgrt_gfx_begin_frame(uint32_t clear_rgba)
{
    g_in_frame = true;
    g_saved_valid = false;
    draw_into(MGRT_NONE32);
    {
        /* the game's clear colour over its back buffer, black around it */
        int x0, y0, x1, y1;
        mgrt_core_screen_rect(&x0, &y0, &x1, &y1);
        if (x0 > 0 || y0 > 0 || x1 < g_screen_w || y1 < g_screen_h) fill(0, 0, g_screen_w, g_screen_h, 0x000000FFu, NULL);
        fill(x0 > 0 ? x0 : 0, y0 > 0 ? y0 : 0, x1 < g_screen_w ? x1 : g_screen_w, y1 < g_screen_h ? y1 : g_screen_h,
             clear_rgba | 0xFFu, NULL);
    }
}

/* The profile's text: drawn into a texture with libogc's 8 x 16 console font (four lines of
 * 80 characters) and over each frame. */
extern u8 console_font_8x16[];

#define OVERLAY_W 640
#define OVERLAY_H 64
static Texture g_overlay;   /* pixels NULL: no text */

static void draw_overlay(void)
{
    if (g_overlay.pixels == NULL) return;
    if (g_target != MGRT_NONE32) return;
    enter_2d();
    set_scissor(0, 0, g_screen_w, g_screen_h);
    bind(&g_overlay, GX_TEXMAP0, false, false);
    GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORD0, GX_TEXMAP0, GX_COLOR0A0);
    GX_SetTevOp(GX_TEVSTAGE0, GX_MODULATE);
    GX_SetBlendMode(GX_BM_BLEND, GX_BL_SRCALPHA, GX_BL_INVSRCALPHA, GX_LO_CLEAR);
    GX_Begin(GX_QUADS, GX_VTXFMT0, 4);
    GX_Position3f32(0.0f, 0.0f, -0.5f); GX_Color1u32(0xFFFFFFFFu); GX_TexCoord2f32(0.0f, 0.0f);
    GX_Position3f32((f32)OVERLAY_W, 0.0f, -0.5f); GX_Color1u32(0xFFFFFFFFu); GX_TexCoord2f32(1.0f, 0.0f);
    GX_Position3f32((f32)OVERLAY_W, (f32)OVERLAY_H, -0.5f); GX_Color1u32(0xFFFFFFFFu); GX_TexCoord2f32(1.0f, 1.0f);
    GX_Position3f32(0.0f, (f32)OVERLAY_H, -0.5f); GX_Color1u32(0xFFFFFFFFu); GX_TexCoord2f32(0.0f, 1.0f);
    GX_End();
    g_state = 0xFFFFFFFFu;
}

void mgrt_gfx_overlay(const char *text)
{
    uint8_t *rows;
    int      i, n = text != NULL ? (int)strlen(text) : 0;
    if (g_overlay.pixels != NULL) retire(g_overlay.pixels);
    g_overlay.pixels = NULL;
    if (n == 0) return;
    rows = (uint8_t *)malloc(OVERLAY_W * OVERLAY_H * 4);
    g_overlay.pixels = memalign(32, OVERLAY_W * OVERLAY_H * 4);
    if (rows == NULL || g_overlay.pixels == NULL) {
        free(rows);
        free(g_overlay.pixels);
        g_overlay.pixels = NULL;
        return;
    }
    for (i = 0; i < OVERLAY_W * OVERLAY_H; i++) {   /* half transparent black */
        rows[i * 4] = rows[i * 4 + 1] = rows[i * 4 + 2] = 0;
        rows[i * 4 + 3] = 0x80;
    }
    for (i = 0; i < n && i < 4 * 80; i++) {
        const u8 *glyph = &console_font_8x16[(unsigned char)text[i] * 16];
        const int cx = (i % 80) * 8, cy = (i / 80) * 16;
        int       row, col;
        for (row = 0; row < 16; row++)
            for (col = 0; col < 8; col++)
                if (glyph[row] & (0x80 >> col)) memset(rows + ((cy + row) * OVERLAY_W + cx + col) * 4, 0xFF, 4);
    }
    tile_rgba8((uint8_t *)g_overlay.pixels, rows, OVERLAY_W, OVERLAY_H);
    free(rows);
    DCFlushRange(g_overlay.pixels, OVERLAY_W * OVERLAY_H * 4);
    GX_InvalidateTexAll();
    g_overlay.width = OVERLAY_W;
    g_overlay.height = OVERLAY_H;
    g_overlay.pow2 = false;
    GX_InitTexObj(&g_overlay.object, g_overlay.pixels, OVERLAY_W, OVERLAY_H, GX_TF_RGBA8, GX_CLAMP, GX_CLAMP, GX_FALSE);
}

void mgrt_gfx_end_frame(void)
{
    uint64_t t0 = 0;
    if (!g_in_frame) return;
    if (g_target != MGRT_NONE32) mgrt_gfx_set_target(MGRT_NONE32);
    draw_overlay();
    if (g_mgrt_profile) t0 = mgrt_plat_time_us();
    GX_DrawDone();
    /* the copy clears the buffer for the next frame */
    GX_SetZMode(GX_TRUE, GX_LEQUAL, GX_TRUE);
    GX_SetColorUpdate(GX_TRUE);
    GX_CopyDisp(g_xfb[g_xfb_next], GX_TRUE);
    GX_Flush();
    VIDEO_SetNextFramebuffer(g_xfb[g_xfb_next]);
    VIDEO_Flush();
    VIDEO_WaitVSync();
    if (g_mgrt_profile) mgrt_profile_add(MGRT_PROF_WAIT, mgrt_plat_time_us() - t0);
    g_xfb_next ^= 1;
    g_in_frame = false;
    g_mode_3d = -1;
    while (g_retired_count > 0) free(g_retired[--g_retired_count]);
}

/* One quad in screen pixels (top left, top right, bottom right, bottom left). */
void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba)
{
    int i;
    apply_2d(texture);
    GX_Begin(GX_QUADS, GX_VTXFMT0, 4);
    for (i = 0; i < 4; i++) {
        GX_Position3f32(xy[i * 2], xy[i * 2 + 1], -0.5f);
        GX_Color1u32(rgba);
        GX_TexCoord2f32(uv[i * 2], uv[i * 2 + 1]);
    }
    GX_End();
}

/* --- textures -------------------------------------------------------------------------------- */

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
    return a->format >= MGRT_TEX_RGBA8 && a->format <= MGRT_TEX_ARGB4444 && w >= 4 && h >= 4 && w <= MAX_SIDE &&
           h <= MAX_SIDE && (w & 3u) == 0 && (h & 3u) == 0 && (a->stored_rows == 0 || a->stored_rows == h);
}

/* The pixels of an asset in GX's tiles, in new memory. */
static void *upload(const MgrtTextureAsset *a, uint32_t *size, uint8_t *format)
{
    const uint32_t w = a->stored_width, h = a->stored_height;
    const uint32_t bpp = a->format == MGRT_TEX_RGBA8 ? 4u : 2u;
    void          *pixels;
    *size = w * h * bpp;
    pixels = memalign(32, *size);
    if (pixels == NULL) return NULL;
    if (bpp == 4) {
        tile_rgba8((uint8_t *)pixels, (const uint8_t *)(a + 1), w, h);
        *format = GX_TF_RGBA8;
    } else {
        tile_16((uint16_t *)pixels, (const uint16_t *)(const void *)(a + 1), w, h, a->format);
        *format = a->format == MGRT_TEX_RGB565 ? GX_TF_RGB565 : GX_TF_RGB5A3;
    }
    DCFlushRange(pixels, *size);
    GX_InvalidateTexAll();
    return pixels;
}

static void init_object(Texture *t)
{
    t->pow2 = (t->width & (t->width - 1)) == 0 && (t->height & (t->height - 1)) == 0;
    GX_InitTexObj(&t->object, t->pixels, t->width, t->height, t->format, GX_CLAMP, GX_CLAMP, GX_FALSE);
}

uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture)
{
    uint32_t i;
    if (!usable(texture)) return MGRT_NONE32;
    for (i = 0; i < MAX_TEXTURES; i++) {
        Texture *t = &g_textures[i];
        if (t->pixels != NULL) continue;
        t->pixels = upload(texture, &t->size, &t->format);
        if (t->pixels == NULL) {
            mgrt_plat_log("mgrt: no memory for a texture\n");
            return MGRT_NONE32;
        }
        t->width = texture->stored_width;
        t->height = texture->stored_height;
        t->target = false;
        init_object(t);
        return i;
    }
    mgrt_plat_log("mgrt: too many textures\n");
    return MGRT_NONE32;
}

/* SetData: draws of this frame may still read the old pixels, so the new ones go into new
 * memory. */
bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture)
{
    Texture *t = texture_of(handle);
    void    *pixels;
    uint32_t size;
    uint8_t  format;
    if (t == NULL || t->target || !usable(texture) || t->width != texture->stored_width || t->height != texture->stored_height)
        return false;
    pixels = upload(texture, &size, &format);
    if (pixels == NULL) return false;
    retire(t->pixels);
    t->pixels = pixels;
    t->size = size;
    t->format = format;
    init_object(t);
    g_state = 0xFFFFFFFFu;
    return true;
}

void mgrt_gfx_texture_unload(uint32_t handle)
{
    Texture *t = texture_of(handle);
    if (t == NULL) return;
    if (handle == g_target) mgrt_gfx_set_target(MGRT_NONE32);
    retire(t->pixels);
    t->pixels = NULL;
    t->target = false;
    g_state = 0xFFFFFFFFu;
}

uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba) { (void)size; (void)rgba; return MGRT_NONE32; }
void     mgrt_gfx_cube_unload(uint32_t cube) { (void)cube; }

/* --- 3D ---------------------------------------------------------------------------------------- */

static uint8_t to8(float f)
{
    return (uint8_t)(f <= 0.0f ? 0 : f >= 1.0f ? 255 : (int)(f * 255.0f + 0.5f));
}

static uint32_t rgba_of(float r, float g, float b, float a)
{
    return ((uint32_t)to8(r) << 24) | ((uint32_t)to8(g) << 16) | ((uint32_t)to8(b) << 8) | (uint32_t)to8(a);
}

static GXColor color_of(const float *rgb)
{
    const GXColor c = { to8(rgb[0]), to8(rgb[1]), to8(rgb[2]), 255 };
    return c;
}

/* TEV stage helpers: colour out = d + lerp(a, b, c), alpha likewise. */
static void stage_color(int s, u8 a, u8 b, u8 c, u8 d, u8 scale, u8 out)
{
    GX_SetTevColorIn((u8)s, a, b, c, d);
    GX_SetTevColorOp((u8)s, GX_TEV_ADD, GX_TB_ZERO, scale, GX_TRUE, out);
}

static void stage_alpha(int s, u8 a, u8 b, u8 c, u8 d, u8 out)
{
    GX_SetTevAlphaIn((u8)s, a, b, c, d);
    GX_SetTevAlphaOp((u8)s, GX_TEV_ADD, GX_TB_ZERO, GX_CS_SCALE_1, GX_TRUE, out);
}

static void stage_keep_alpha(int s)
{
    stage_alpha(s, GX_CA_ZERO, GX_CA_ZERO, GX_CA_ZERO, GX_CA_APREV, GX_TEVPREV);
}

/* GX's alpha compare for AlphaTestEffect (see MgrtState3D). */
static void set_alpha_test(const MgrtState3D *st)
{
    const float *t = st->alpha_test;
    if (st->alpha_mode == MGRT_ALPHA_TEST_LESS) {
        /* keep: (a < ref) ? t2 >= 0 : t3 >= 0 */
        const bool lo = t[2] >= 0.0f, hi = t[3] >= 0.0f;
        int        ref = (int)ceilf(t[0] * 255.0f);
        ref = ref < 0 ? 0 : ref > 255 ? 255 : ref;
        if (lo && hi)      GX_SetAlphaCompare(GX_ALWAYS, 0, GX_AOP_AND, GX_ALWAYS, 0);
        else if (lo)       GX_SetAlphaCompare(GX_LESS, (u8)ref, GX_AOP_AND, GX_ALWAYS, 0);
        else if (hi)       GX_SetAlphaCompare(GX_GEQUAL, (u8)ref, GX_AOP_AND, GX_ALWAYS, 0);
        else               GX_SetAlphaCompare(GX_NEVER, 0, GX_AOP_AND, GX_ALWAYS, 0);
    } else if (st->alpha_mode == MGRT_ALPHA_TEST_EQUAL) {
        /* keep: (|a - t0| < t1) ? t2 >= 0 : t3 >= 0 */
        const bool in = t[2] >= 0.0f, out = t[3] >= 0.0f;
        float      lo = (t[0] - t[1]) * 255.0f, hi = (t[0] + t[1]) * 255.0f;
        int        l = (int)floorf(lo), h = (int)ceilf(hi);
        l = l < 0 ? 0 : l > 255 ? 255 : l;
        h = h < 0 ? 0 : h > 255 ? 255 : h;
        if (in && out)     GX_SetAlphaCompare(GX_ALWAYS, 0, GX_AOP_AND, GX_ALWAYS, 0);
        else if (in)       GX_SetAlphaCompare(GX_GREATER, (u8)l, GX_AOP_AND, GX_LESS, (u8)h);
        else if (out)      GX_SetAlphaCompare(GX_LEQUAL, (u8)l, GX_AOP_OR, GX_GEQUAL, (u8)h);
        else               GX_SetAlphaCompare(GX_NEVER, 0, GX_AOP_AND, GX_ALWAYS, 0);
    } else {
        GX_SetAlphaCompare(GX_ALWAYS, 0, GX_AOP_AND, GX_ALWAYS, 0);
    }
}

void mgrt_gfx_draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *v, int vertex_count,
                      const uint32_t *indices, int count, const MgrtState3D *state)
{
    Texture *tex = texture_of(texture);
    Texture *tex2 = state->texture2 != MGRT_NONE32 ? texture_of(state->texture2) : NULL;
    Texture *env = state->env_map != MGRT_NONE32 && !state->env_is_cube ? texture_of(state->env_map) : NULL;
    bool     specular = false, fog = false, ortho = true;
    float    wmin = 0, wmax = 0, zmin = 0, zmax = 0, za = 0, zb = 0;
    int      i, s = 0;
    Mtx44    projection;
    Mtx      identity;

    if (count <= 0 || vertex_count <= 0) return;

    /* perspective (z affine in w) or orthographic (w = 1) */
    for (i = 0; i < vertex_count; i++) {
        if (i == 0 || v[i].w < wmin) { wmin = v[i].w; zmin = v[i].z; }
        if (i == 0 || v[i].w > wmax) { wmax = v[i].w; zmax = v[i].z; }
        if (v[i].w < 0.9999f || v[i].w > 1.0001f) ortho = false;
        if (v[i].specular[0] > 0.0f || v[i].specular[1] > 0.0f || v[i].specular[2] > 0.0f) specular = true;
        if (v[i].fog > 0.0f) fog = true;
    }
    if (!ortho) {
        if (wmax - wmin > 1e-6f) {
            za = (zmax - zmin) / (wmax - wmin);
            zb = zmin - za * wmin;
        } else {   /* one w: keep the depth it has there */
            za = 0.0f;
            zb = zmin;
        }
    }
    if (env != NULL) specular = false;   /* EnvironmentMapEffect has none: colour 1 is the amount */

    /* vertex format, projection, viewport */
    GX_ClearVtxDesc();
    GX_SetVtxDesc(GX_VA_POS, GX_DIRECT);
    GX_SetVtxDesc(GX_VA_CLR0, GX_DIRECT);
    GX_SetVtxDesc(GX_VA_CLR1, GX_DIRECT);
    GX_SetVtxDesc(GX_VA_TEX0, GX_DIRECT);
    GX_SetVtxDesc(GX_VA_TEX1, GX_DIRECT);
    memset(projection, 0, sizeof(projection));
    projection[0][0] = 1.0f;
    projection[1][1] = 1.0f;
    if (ortho) {
        /* in: (x, y, z), w = 1; out z = z - 1 (GX's -1..0) */
        projection[2][2] = 1.0f;
        projection[2][3] = -1.0f;
        projection[3][3] = 1.0f;
        GX_LoadProjectionMtx(projection, GX_ORTHOGRAPHIC);
    } else {
        /* in: (x, y, -w); out w = w, out z = (a w + b) - w = -(1 - a) * (-w) + b */
        projection[2][2] = 1.0f - za;
        projection[2][3] = zb;
        projection[3][2] = -1.0f;
        GX_LoadProjectionMtx(projection, GX_PERSPECTIVE);
    }
    guMtxIdentity(identity);
    GX_LoadPosMtxImm(identity, GX_PNMTX0);
    GX_SetViewport(state->viewport[0] * g_sx, state->viewport[1], state->viewport[2] * g_sx, state->viewport[3], 0.0f, 1.0f);
    g_mode_3d = 1;
    g_state = 0xFFFFFFFFu;

    /* depth, blend, alpha test */
    if (state->depth != MGRT_DEPTH_NONE)
        GX_SetZMode(GX_TRUE, GX_LEQUAL, state->depth == MGRT_DEPTH_WRITE ? GX_TRUE : GX_FALSE);
    else
        GX_SetZMode(GX_FALSE, GX_ALWAYS, GX_FALSE);
    set_blend(g_blend);
    set_alpha_test(state);
    GX_SetZCompLoc(state->alpha_mode != MGRT_ALPHA_TEST_NONE ? GX_FALSE : GX_TRUE);   /* after the test */

    /* TEV: the surface, then what MonoGame's pixel shader adds */
    GX_SetNumChans(2);
    GX_SetNumTexGens(2);
    if (tex != NULL) {
        bind(tex, GX_TEXMAP0, g_linear, g_wrap);
        GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORD0, GX_TEXMAP0, GX_COLOR0A0);
        GX_SetTevOp(GX_TEVSTAGE0, GX_MODULATE);
    } else {
        GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR0A0);
        GX_SetTevOp(GX_TEVSTAGE0, GX_PASSCLR);
    }
    s = 1;
    if (tex2 != NULL) {   /* 2 * t1 * t2 */
        bind(tex2, GX_TEXMAP1, state->linear2, state->wrap2);
        GX_SetTevOrder((u8)s, GX_TEXCOORD1, GX_TEXMAP1, GX_COLORNULL);
        stage_color(s, GX_CC_ZERO, GX_CC_CPREV, GX_CC_TEXC, GX_CC_ZERO, GX_CS_SCALE_2, GX_TEVPREV);
        stage_alpha(s, GX_CA_ZERO, GX_CA_APREV, GX_CA_TEXA, GX_CA_ZERO, GX_TEVPREV);
        s++;
    }
    if (env != NULL) {
        bind(env, GX_TEXMAP1, true, false);
        /* reg 0 = e * a */
        GX_SetTevOrder((u8)s, GX_TEXCOORD1, GX_TEXMAP1, GX_COLORNULL);
        stage_color(s, GX_CC_ZERO, GX_CC_TEXC, GX_CC_APREV, GX_CC_ZERO, GX_CS_SCALE_1, GX_TEVREG0);
        stage_alpha(s, GX_CA_ZERO, GX_CA_TEXA, GX_CA_APREV, GX_CA_ZERO, GX_TEVREG0);
        s++;
        /* rgb = lerp(rgb, e * a, amount) (the amount in colour 1) */
        GX_SetTevOrder((u8)s, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR1A1);
        stage_color(s, GX_CC_CPREV, GX_CC_C0, GX_CC_RASC, GX_CC_ZERO, GX_CS_SCALE_1, GX_TEVPREV);
        stage_keep_alpha(s);
        s++;
        if (state->env_specular[0] > 0.0f || state->env_specular[1] > 0.0f || state->env_specular[2] > 0.0f) {
            /* rgb += specular * e.a * a */
            GX_SetTevKColor(GX_KCOLOR0, color_of(state->env_specular));
            GX_SetTevKColorSel((u8)s, GX_TEV_KCSEL_K0);
            GX_SetTevOrder((u8)s, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLORNULL);
            stage_color(s, GX_CC_ZERO, GX_CC_KONST, GX_CC_A0, GX_CC_CPREV, GX_CS_SCALE_1, GX_TEVPREV);
            stage_keep_alpha(s);
            s++;
        }
    }
    if (specular) {   /* rgb += specular * a */
        GX_SetTevOrder((u8)s, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR1A1);
        stage_color(s, GX_CC_ZERO, GX_CC_RASC, GX_CC_APREV, GX_CC_CPREV, GX_CS_SCALE_1, GX_TEVPREV);
        stage_keep_alpha(s);
        s++;
    }
    if (fog) {   /* rgb = lerp(rgb, fog colour * a, fog) (the fog in colour 1's alpha) */
        GX_SetTevKColor(GX_KCOLOR1, color_of(state->fog_color));
        GX_SetTevKColorSel((u8)s, GX_TEV_KCSEL_K1);
        GX_SetTevOrder((u8)s, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLORNULL);
        stage_color(s, GX_CC_ZERO, GX_CC_KONST, GX_CC_APREV, GX_CC_ZERO, GX_CS_SCALE_1, GX_TEVREG1);
        stage_keep_alpha(s);
        s++;
        GX_SetTevOrder((u8)s, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR1A1);
        stage_color(s, GX_CC_CPREV, GX_CC_C1, GX_CC_RASA, GX_CC_ZERO, GX_CS_SCALE_1, GX_TEVPREV);
        stage_keep_alpha(s);
        s++;
    }
    GX_SetNumTevStages((u8)s);

    /* the vertices, in batches GX's 16-bit count takes */
    {
        const int  per = primitive == MGRT_PRIM_LINES ? 2 : 3;
        const int  most = 65535 / per * per;
        int        first;
        for (first = 0; first + per <= count; first += most) {
            int n = count - first < most ? count - first : most;
            n -= n % per;
            GX_Begin(primitive == MGRT_PRIM_LINES ? GX_LINES : GX_TRIANGLES, GX_VTXFMT1, (u16)n);
            for (i = first; i < first + n; i++) {
                const MgrtVertex3D *p = &v[indices[i]];
                float               u1 = p->u2, v1 = p->v2;
                uint32_t            c1;
                if (env != NULL) {
                    float dir[3] = { p->env[0], p->env[1], p->env[2] };
                    mgrt_env_sphere_uv(dir, &u1, &v1);
                    c1 = rgba_of(p->env[3], p->env[3], p->env[3], p->fog);
                } else {
                    c1 = rgba_of(p->specular[0], p->specular[1], p->specular[2], p->fog);
                }
                if (ortho) GX_Position3f32(p->x / p->w, p->y / p->w, p->z / p->w);
                else       GX_Position3f32(p->x, p->y, -p->w);
                GX_Color1u32(rgba_of(p->diffuse[0], p->diffuse[1], p->diffuse[2], p->diffuse[3]));
                GX_Color1u32(c1);
                GX_TexCoord2f32(p->u, p->v);
                GX_TexCoord2f32(u1, v1);
            }
            GX_End();
        }
    }

    /* back to the quads' state */
    GX_SetZMode(GX_FALSE, GX_ALWAYS, GX_FALSE);
    GX_SetAlphaCompare(GX_ALWAYS, 0, GX_AOP_AND, GX_ALWAYS, 0);
    GX_SetZCompLoc(GX_TRUE);
    GX_SetNumChans(1);
    GX_SetNumTexGens(1);
    GX_SetNumTevStages(1);
    g_mode_3d = -1;
}

/* --- 3D in hardware -----------------------------------------------------------------------
 * A BasicEffect draw the core offers (lit without vertex colours, or unlit; no fog) goes to GX
 * as it is: World View as GX's position matrix (its inverse transpose for the normals), the
 * projection rebuilt in GX's form (perspective or orthographic; any other goes back to the core),
 * BasicEffect's three directional lights as GX lights (diffuse on colour 0, specular on colour 1
 * with its own lights), the emissive + ambient term added by a TEV stage, the texture and the
 * specular (times the alpha) by TEV stages as in the core's path; GX clips and culls. The CPU
 * only hands the vertices over. Differences to BasicEffect: the specular's half vector is taken
 * from the direction from the draw's centre to the eye (exact at the centre), and GX has no
 * power: its attenuation x^2 / (k0 + (1 - k0) x^2) is fitted to x^power (as libogc's
 * GX_InitLightShininess, with k0 found by least squares); colours are 8 bits
 * (light sums above 1 are cut). MGRT_WII_NO_DIRECT turns it off for comparisons. */

/* k0 of the fit to x^power (least squares over 0..1), the last one kept. */
static float shininess_k0(float power)
{
    static float last_power = -1.0f, last_k0 = 1.0f;
    float        best = 1e30f, k0, best_k0 = 1.0f;
    if (power == last_power) return last_k0;
    for (k0 = 0.001f; k0 <= 4096.0f; k0 *= 1.05f) {   /* above 1 the lobe narrows (1 - k0 < 0) */
        float err = 0.0f, x;
        for (x = 0.0f; x <= 1.0f; x += 1.0f / 64.0f) {
            const float f = x * x / (k0 + (1.0f - k0) * x * x), d = f - powf(x, power);
            err += d * d;
        }
        if (err < best) { best = err; best_k0 = k0; }
    }
    last_power = power;
    last_k0 = best_k0;
    return best_k0;
}

static GXColor color4(float r, float g, float b, float a)
{
    const GXColor c = { to8(r), to8(g), to8(b), to8(a) };
    return c;
}

/* XNA's (row vectors) a * b, 4x4. */
static void mul44(const float *a, const float *b, float *o)
{
    int r, c;
    for (r = 0; r < 4; r++)
        for (c = 0; c < 4; c++)
            o[r * 4 + c] = a[r * 4] * b[c] + a[r * 4 + 1] * b[4 + c] + a[r * 4 + 2] * b[8 + c] + a[r * 4 + 3] * b[12 + c];
}

/* GX's projection from XNA's (z from 0..w to GX's -w..0), or false for another form. */
static bool gx_projection(const float *p, Mtx44 m)
{
    memset(m, 0, sizeof(Mtx44));
    if (p[1] == 0 && p[2] == 0 && p[3] == 0 && p[4] == 0 && p[6] == 0 && p[7] == 0 && p[11] == -1.0f &&
        p[12] == 0 && p[13] == 0 && p[15] == 0) {
        m[0][0] = p[0]; m[0][2] = p[8];
        m[1][1] = p[5]; m[1][2] = p[9];
        m[2][2] = p[10] + 1.0f; m[2][3] = p[14];   /* z - w, w = -z */
        m[3][2] = -1.0f;
        GX_LoadProjectionMtx(m, GX_PERSPECTIVE);
        return true;
    }
    if (p[1] == 0 && p[2] == 0 && p[3] == 0 && p[4] == 0 && p[6] == 0 && p[7] == 0 && p[8] == 0 && p[9] == 0 &&
        p[11] == 0 && p[15] == 1.0f) {
        m[0][0] = p[0]; m[0][3] = p[12];
        m[1][1] = p[5]; m[1][3] = p[13];
        m[2][2] = p[10]; m[2][3] = p[14] - 1.0f;   /* z - 1 */
        m[3][3] = 1.0f;
        GX_LoadProjectionMtx(m, GX_ORTHOGRAPHIC);
        return true;
    }
    return false;
}

bool mgrt_gfx_draw_3d_direct(const MgrtDraw3D *d, const MgrtState3D *state)
{
    static const u8 prims[4] = { GX_TRIANGLES, GX_TRIANGLESTRIP, GX_LINES, GX_LINESTRIP };
    const bool lines = d->primitive >= 2, strip = d->primitive == 1 || d->primitive == 3;
    const int  n = strip ? d->primitive_count + (lines ? 1 : 2) : d->primitive_count * (lines ? 2 : 3);
    Texture   *tex = d->texture >= 0 && d->texture_handle != MGRT_NONE32 ? texture_of(d->texture_handle) : NULL;
    const bool vcolor = !d->lighting && d->vertex_color;
    bool       specular = false;
    float      mv[16], centre[3] = { 0, 0, 0 }, lo[3], hi[3];
    Mtx44      projection;
    Mtx        pos, nrm;
    int        i, k, s;

#ifdef MGRT_WII_NO_DIRECT
    return false;
#endif
    if (d->primitive < 0 || d->primitive > 3 || d->position < 0 || d->vertex_count <= 0 || n <= 0) return false;
    if (d->lighting && d->normal < 0) return false;
    if (strip && n > 65535) return false;
    if (d->indices != NULL) {   /* every index inside the vertices */
        for (i = 0; i < n; i++) {
            const uint32_t v = d->index_size == 2 ? ((const uint16_t *)d->indices)[i] : ((const uint32_t *)d->indices)[i];
            if (v >= (uint32_t)d->vertex_count) return false;
        }
    } else if (n > d->vertex_count) {
        return false;
    }
    if (!gx_projection(d->projection, projection)) return false;

    /* World View: GX's position matrix (column vectors), and for the normals its inverse
     * transpose */
    mul44(d->world, d->view, mv);
    for (i = 0; i < 3; i++)
        for (k = 0; k < 4; k++) pos[i][k] = mv[k * 4 + i];
    GX_LoadPosMtxImm(pos, GX_PNMTX0);
    {
        Mtx inv;
        if (guMtxInverse(pos, inv) == 0) return false;   /* (projection already loaded: set again below) */
        guMtxTranspose(inv, nrm);
        {   /* GX does not normalize: undo a uniform scale (BasicEffect normalizes) */
            const float det = pos[0][0] * (pos[1][1] * pos[2][2] - pos[1][2] * pos[2][1]) -
                              pos[0][1] * (pos[1][0] * pos[2][2] - pos[1][2] * pos[2][0]) +
                              pos[0][2] * (pos[1][0] * pos[2][1] - pos[1][1] * pos[2][0]);
            const float scale = cbrtf(fabsf(det));
            for (i = 0; i < 3; i++)
                for (k = 0; k < 3; k++) nrm[i][k] *= scale;
        }
        GX_LoadNrmMtxImm(nrm, GX_PNMTX0);
    }
    GX_SetViewport(state->viewport[0] * g_sx, state->viewport[1], state->viewport[2] * g_sx, state->viewport[3], 0.0f, 1.0f);
    g_mode_3d = 2;
    g_state = 0xFFFFFFFFu;

    /* lights, in eye space */
    if (d->lighting) {
        float     c_eye[3], e[3], len;
        u8        diffuse_mask = 0, specular_mask = 0;
        const float k0 = shininess_k0(d->specular_power);
        for (i = 0; i < d->vertex_count; i++) {
            float p[3];
            memcpy(p, d->vertices + (size_t)i * (size_t)d->stride + d->position, sizeof(p));
            for (k = 0; k < 3; k++) {
                if (i == 0 || p[k] < lo[k]) lo[k] = p[k];
                if (i == 0 || p[k] > hi[k]) hi[k] = p[k];
            }
        }
        for (k = 0; k < 3; k++) centre[k] = (lo[k] + hi[k]) * 0.5f;
        for (k = 0; k < 3; k++) c_eye[k] = centre[0] * mv[k] + centre[1] * mv[4 + k] + centre[2] * mv[8 + k] + mv[12 + k];
        len = sqrtf(c_eye[0] * c_eye[0] + c_eye[1] * c_eye[1] + c_eye[2] * c_eye[2]);
        for (k = 0; k < 3; k++) e[k] = len > 1e-6f ? -c_eye[k] / len : (k == 2 ? 1.0f : 0.0f);
        for (i = 0; i < 3; i++) {
            const float *dir = d->light_dir[i], *ld = d->light_diffuse[i], *ls = d->light_specular[i];
            const float *v = d->view;
            float        l[3], h[3];
            GXLightObj   light;
            for (k = 0; k < 3; k++) l[k] = dir[0] * v[k] + dir[1] * v[4 + k] + dir[2] * v[8 + k];   /* the way it shines */
            len = sqrtf(l[0] * l[0] + l[1] * l[1] + l[2] * l[2]);
            if (len <= 0.0f) continue;
            for (k = 0; k < 3; k++) l[k] /= len;
            if (ld[0] > 0 || ld[1] > 0 || ld[2] > 0) {
                GX_InitLightPos(&light, -l[0] * 1.0e18f, -l[1] * 1.0e18f, -l[2] * 1.0e18f);
                GX_InitLightColor(&light, color4(ld[0], ld[1], ld[2], 1.0f));
                GX_InitLightAttn(&light, 1.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f);
                GX_InitLightDir(&light, l[0], l[1], l[2]);
                GX_LoadLightObj(&light, (u8)(GX_LIGHT0 << i));
                diffuse_mask |= (u8)(GX_LIGHT0 << i);
            }
            if ((ls[0] > 0 || ls[1] > 0 || ls[2] > 0) && (d->specular[0] > 0 || d->specular[1] > 0 || d->specular[2] > 0)) {
                for (k = 0; k < 3; k++) h[k] = e[k] - l[k];
                len = sqrtf(h[0] * h[0] + h[1] * h[1] + h[2] * h[2]);
                if (len <= 1e-6f) continue;
                for (k = 0; k < 3; k++) h[k] /= len;
                GX_InitSpecularDirHA(&light, l[0], l[1], l[2], h[0], h[1], h[2]);
                GX_InitLightColor(&light, color4(ls[0], ls[1], ls[2], 1.0f));
                GX_InitLightAttn(&light, 0.0f, 0.0f, 1.0f, k0, 0.0f, 1.0f - k0);
                GX_LoadLightObj(&light, (u8)(GX_LIGHT3 << i));
                specular_mask |= (u8)(GX_LIGHT3 << i);
            }
        }
        specular = specular_mask != 0;
        GX_SetChanCtrl(GX_COLOR0, GX_ENABLE, GX_SRC_REG, GX_SRC_REG, diffuse_mask, GX_DF_CLAMP, GX_AF_NONE);
        GX_SetChanCtrl(GX_ALPHA0, GX_DISABLE, GX_SRC_REG, GX_SRC_REG, GX_LIGHTNULL, GX_DF_NONE, GX_AF_NONE);
        GX_SetChanMatColor(GX_COLOR0A0, color4(d->diffuse[0], d->diffuse[1], d->diffuse[2], d->diffuse[3]));
        GX_SetChanAmbColor(GX_COLOR0A0, color4(0, 0, 0, 0));
        GX_SetChanCtrl(GX_COLOR1A1, specular ? GX_ENABLE : GX_DISABLE, GX_SRC_REG, GX_SRC_REG, specular_mask, GX_DF_NONE,
                       GX_AF_SPEC);
        GX_SetChanMatColor(GX_COLOR1A1, color4(d->specular[0], d->specular[1], d->specular[2], 1.0f));
        GX_SetChanAmbColor(GX_COLOR1A1, color4(0, 0, 0, 0));
    } else {
        GX_SetChanCtrl(GX_COLOR0A0, GX_DISABLE, GX_SRC_REG, vcolor ? GX_SRC_VTX : GX_SRC_REG, GX_LIGHTNULL, GX_DF_NONE,
                       GX_AF_NONE);
        GX_SetChanMatColor(GX_COLOR0A0, color4(d->diffuse[0], d->diffuse[1], d->diffuse[2], d->diffuse[3]));
    }

    /* depth, blend, alpha test, culling (XNA's by the winding on the screen; GX's front faces
     * are the clockwise ones) */
    if (state->depth != MGRT_DEPTH_NONE)
        GX_SetZMode(GX_TRUE, GX_LEQUAL, state->depth == MGRT_DEPTH_WRITE ? GX_TRUE : GX_FALSE);
    else
        GX_SetZMode(GX_FALSE, GX_ALWAYS, GX_FALSE);
    set_blend(g_blend);
    set_alpha_test(state);
    GX_SetZCompLoc(state->alpha_mode != MGRT_ALPHA_TEST_NONE ? GX_FALSE : GX_TRUE);
    GX_SetCullMode(lines || d->cull == 0 ? GX_CULL_NONE : d->cull == 1 ? GX_CULL_FRONT : GX_CULL_BACK);

    /* TEV: colour + emissive, times the texture, + specular times the alpha */
    GX_SetNumChans(specular ? 2 : 1);
    GX_SetNumTexGens(tex != NULL ? 1 : 0);
    GX_SetTevKColor(GX_KCOLOR0, color4(d->lighting ? d->emissive[0] : 0, d->lighting ? d->emissive[1] : 0,
                                       d->lighting ? d->emissive[2] : 0, 0));
    GX_SetTevKColorSel(GX_TEVSTAGE0, GX_TEV_KCSEL_K0);
    GX_SetTevOrder(GX_TEVSTAGE0, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR0A0);
    stage_color(0, GX_CC_KONST, GX_CC_ZERO, GX_CC_ZERO, GX_CC_RASC, GX_CS_SCALE_1, GX_TEVPREV);
    stage_alpha(0, GX_CA_ZERO, GX_CA_ZERO, GX_CA_ZERO, GX_CA_RASA, GX_TEVPREV);
    s = 1;
    if (tex != NULL) {
        bind(tex, GX_TEXMAP0, g_linear, g_wrap);
        GX_SetTevOrder((u8)s, GX_TEXCOORD0, GX_TEXMAP0, GX_COLORNULL);
        stage_color(s, GX_CC_ZERO, GX_CC_CPREV, GX_CC_TEXC, GX_CC_ZERO, GX_CS_SCALE_1, GX_TEVPREV);
        stage_alpha(s, GX_CA_ZERO, GX_CA_APREV, GX_CA_TEXA, GX_CA_ZERO, GX_TEVPREV);
        s++;
    }
    if (specular) {
        GX_SetTevOrder((u8)s, GX_TEXCOORDNULL, GX_TEXMAP_NULL, GX_COLOR1A1);
        stage_color(s, GX_CC_ZERO, GX_CC_RASC, GX_CC_APREV, GX_CC_CPREV, GX_CS_SCALE_1, GX_TEVPREV);
        stage_keep_alpha(s);
        s++;
    }
    GX_SetNumTevStages((u8)s);

    /* the vertices */
    GX_ClearVtxDesc();
    GX_SetVtxDesc(GX_VA_POS, GX_DIRECT);
    if (d->lighting) GX_SetVtxDesc(GX_VA_NRM, GX_DIRECT);
    if (vcolor) GX_SetVtxDesc(GX_VA_CLR0, GX_DIRECT);
    if (tex != NULL) GX_SetVtxDesc(GX_VA_TEX0, GX_DIRECT);
    {
        const int per = strip ? n : lines ? 2 : 3;
        const int most = strip ? n : 65535 / per * per;
        int       first;
        for (first = 0; first < n; first += most) {
            const int count = n - first < most ? n - first : most;
            GX_Begin(prims[d->primitive], GX_VTXFMT2, (u16)count);
            for (i = first; i < first + count; i++) {
                const uint32_t idx = d->indices == NULL ? (uint32_t)i
                                     : d->index_size == 2 ? ((const uint16_t *)d->indices)[i] : ((const uint32_t *)d->indices)[i];
                const uint8_t *src = d->vertices + (size_t)idx * (size_t)d->stride;
                float          f[3];
                memcpy(f, src + d->position, sizeof(f));
                GX_Position3f32(f[0], f[1], f[2]);
                if (d->lighting) {
                    memcpy(f, src + d->normal, sizeof(f));
                    GX_Normal3f32(f[0], f[1], f[2]);
                }
                if (vcolor) {
                    const uint8_t *c = src + d->color;   /* Color: a native uint (A, B, G, R in memory) */
                    GX_Color1u32(rgba_of(d->diffuse[0] * (float)c[3] / 255.0f, d->diffuse[1] * (float)c[2] / 255.0f,
                                         d->diffuse[2] * (float)c[1] / 255.0f, d->diffuse[3] * (float)c[0] / 255.0f));
                }
                if (tex != NULL) {
                    memcpy(f, src + d->texture, 8);
                    GX_TexCoord2f32(f[0] * d->us, f[1] * d->vs);
                }
            }
            GX_End();
        }
    }

    /* back to the quads' state */
    GX_SetChanCtrl(GX_COLOR0A0, GX_DISABLE, GX_SRC_VTX, GX_SRC_VTX, GX_LIGHTNULL, GX_DF_NONE, GX_AF_NONE);
    GX_SetChanCtrl(GX_COLOR1A1, GX_DISABLE, GX_SRC_VTX, GX_SRC_VTX, GX_LIGHTNULL, GX_DF_NONE, GX_AF_NONE);
    GX_SetCullMode(GX_CULL_NONE);
    GX_SetZMode(GX_FALSE, GX_ALWAYS, GX_FALSE);
    GX_SetAlphaCompare(GX_ALWAYS, 0, GX_AOP_AND, GX_ALWAYS, 0);
    GX_SetZCompLoc(GX_TRUE);
    GX_SetNumChans(1);
    GX_SetNumTexGens(1);
    GX_SetNumTevStages(1);
    g_mode_3d = -1;
    return true;
}
