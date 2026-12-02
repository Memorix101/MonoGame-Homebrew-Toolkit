/* Graphics natives of the core: textures from the content package, and SpriteBatch.
 *
 * SpriteBatch (framework/xna/Graphics/SpriteBatch.cs) resolves its overloads in C# exactly as
 * MonoGame 3.5 does and hands every sprite here (mgrt_sb_draw). The corners are computed like
 * MonoGame's SpriteBatchItem.Set, the sprites are sorted at End (stable; MonoGame's
 * Array.Sort is not, so with equal keys any order is allowed), transformed by the matrix of
 * Begin and by the scaling layer, and handed to the platform as quads. */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <il2c.h>

#include "mgrt_core.h"
#include "mgrt_package.h"
#include "mgrt_platform.h"

/* --- textures ---------------------------------------------------------------------------- */

#define MGRT_MAX_TEXTURES 256

typedef struct {
    bool     used;
    uint32_t plat;       /* platform handle */
    void    *block;      /* the asset, kept while the platform may point into it */
    float    us, vs;     /* texture coordinates of the game (0..1 over width/height) to stored */
    int32_t  width, height;
    /* Paged texture (flags bit 1, larger than the platform's limit): pages of page_w x page_h
     * pixels, each a texture asset at page_offset[i] inside the asset, uploaded when a sprite
     * from it is drawn; page[i] is its handle in g_tex or -1. */
    bool      paged;
    int32_t   asset;
    uint16_t  cols, rows, page_w, page_h;
    int32_t  *page;
    uint32_t *page_offset, *page_size;
    /* Created by the game (new Texture2D(device, w, h)): its pixels as SetData wrote them,
     * width x height RGBA bytes (XNA Color's memory order), uploaded after every SetData. */
    uint8_t  *rgba;
    /* A RenderTarget2D: the platform renders into it (mgrt_gfx_target_create). */
    bool      target;
    /* A paged texture drawn in 3D: a copy scaled down by halves until it fits (+1: handle). */
    int32_t   reduced1;
} MgrtTex;

#define MGRT_TEX_FLAG_PAGED 2u

static MgrtTex g_tex[MGRT_MAX_TEXTURES];

int32_t mgrt_content_find(const wchar_t *name)
{
    char utf8[256];
    mgrt_core_utf8(name, utf8, sizeof(utf8));
    return mgrt_package_find(utf8);
}

int32_t mgrt_content_type(int32_t asset)
{
    return mgrt_package_type(asset);
}

/* Directory.Exists over the package's raw files. */
int32_t mgrt_content_dir_exists(const wchar_t *path)
{
    char utf8[256];
    int  n;

    mgrt_core_utf8(path, utf8, sizeof(utf8));
    n = (int)strlen(utf8);
    while (n > 0 && (utf8[n - 1] == '/' || utf8[n - 1] == '\\')) utf8[--n] = 0;
    return mgrt_package_has_directory(utf8) ? 1 : 0;
}

/* TitleContainer.OpenStream: the raw bytes of an asset into a byte[] of mgrt_content_size. */
int32_t mgrt_content_size(int32_t asset)
{
    return (int32_t)mgrt_package_size(asset);
}

void mgrt_content_copy(int32_t asset, System_Array *buffer)
{
    if (buffer == NULL || buffer->Length < (intptr_t)mgrt_package_size(asset)) return;
    mgrt_package_read_into(asset, il2c_array_item0ptr__(buffer), (uint32_t)buffer->Length);
}

/* Hands a texture (type 1 layout) to the platform. `owned` is freed with the texture (NULL
 * when the texture lives inside another asset, e.g. a font atlas). Returns the handle or -1. */
static int32_t register_texture(const MgrtTextureAsset *t, void *owned)
{
    uint32_t plat;
    int32_t  i;

    for (i = 0; i < MGRT_MAX_TEXTURES && g_tex[i].used; i++) {}
    if (i == MGRT_MAX_TEXTURES) {
        mgrt_plat_log("mgrt: more than 256 textures\n");
        return -1;
    }
    plat = mgrt_gfx_texture_load(t);
    if (plat == MGRT_NONE32) return -1;
    memset(&g_tex[i], 0, sizeof(g_tex[i]));
    g_tex[i].asset = -1;
    g_tex[i].used = true;
    g_tex[i].plat = plat;
    g_tex[i].block = owned;
    g_tex[i].us = (float)t->content_width / (float)t->stored_width;
    g_tex[i].vs = (float)t->content_height / (float)t->stored_height;
    g_tex[i].width = t->width;
    g_tex[i].height = t->height;
    return i;
}

/* A paged texture: only the header and the page table now; pages come with their first draw. */
static int32_t load_paged(int32_t asset, const MgrtTextureAsset *head)
{
    const uint16_t *grid = (const uint16_t *)(head + 1);
    uint32_t       *table;
    int32_t         i, n;

    for (i = 0; i < MGRT_MAX_TEXTURES && g_tex[i].used; i++) {}
    if (i == MGRT_MAX_TEXTURES) return -1;
    n = grid[0] * grid[1];
    table = (uint32_t *)mgrt_package_read_range(asset, 24, (uint32_t)n * 8u);
    if (table == NULL) return -1;
    memset(&g_tex[i], 0, sizeof(g_tex[i]));
    g_tex[i].used = true;
    g_tex[i].paged = true;
    g_tex[i].plat = MGRT_NONE32;
    g_tex[i].us = g_tex[i].vs = 1.0f;
    g_tex[i].width = head->width;
    g_tex[i].height = head->height;
    g_tex[i].asset = asset;
    g_tex[i].cols = grid[0];
    g_tex[i].rows = grid[1];
    g_tex[i].page_w = head->stored_width;
    g_tex[i].page_h = head->stored_height;
    g_tex[i].page = (int32_t *)malloc(sizeof(int32_t) * (size_t)n);
    g_tex[i].page_offset = (uint32_t *)malloc(sizeof(uint32_t) * (size_t)n);
    g_tex[i].page_size = (uint32_t *)malloc(sizeof(uint32_t) * (size_t)n);
    for (int32_t k = 0; k < n; k++) {
        g_tex[i].page[k] = -1;
        g_tex[i].page_offset[k] = table[k * 2];
        g_tex[i].page_size[k] = table[k * 2 + 1];
    }
    free(table);
    return i;
}

/* The handle of page (col, row) of a paged texture, uploaded on first use; -1 if it fails. */
static int32_t paged_page(MgrtTex *t, int col, int row)
{
    int32_t k = row * t->cols + col, handle;
    void   *block;
    uint64_t t0;

    if (t->page[k] >= 0) return t->page[k];
    t0 = g_mgrt_profile ? mgrt_plat_time_us() : 0;
    block = mgrt_package_read_range(t->asset, t->page_offset[k], t->page_size[k]);
    if (block == NULL) return -1;
    handle = register_texture((const MgrtTextureAsset *)block, NULL);
    free(block);
    if (g_mgrt_profile) mgrt_profile_add(MGRT_PROF_X2, mgrt_plat_time_us() - t0);   /* x2: pages loaded */
    if (handle < 0) {
        mgrt_plat_log("mgrt: no memory for a texture page\n");
        return -1;
    }
    t->page[k] = handle;
    return handle;
}

/* Loads a texture asset. Returns the handle the framework keeps in Texture2D, or -1. */
int32_t mgrt_texture_load(int32_t asset, int32_t *width, int32_t *height)
{
    uint32_t size;
    void    *block;
    int32_t  handle;

    if (mgrt_package_type(asset) != MGRT_ASSET_TEXTURE) return -1;
    if (mgrt_package_size(asset) >= 24) {
        MgrtTextureAsset *head = (MgrtTextureAsset *)mgrt_package_read_range(asset, 0, 24);
        if (head != NULL && (head->flags & MGRT_TEX_FLAG_PAGED) != 0) {
            handle = load_paged(asset, head);
            free(head);
            if (handle < 0) return -1;
            *width = g_tex[handle].width;
            *height = g_tex[handle].height;
            return handle;
        }
        free(head);
    }
    block = mgrt_package_read(asset, &size);
    if (block == NULL) return -1;
    /* The platform has copied the pixels; the asset is not needed any more. */
    handle = register_texture((const MgrtTextureAsset *)block, NULL);
    free(block);
    if (handle < 0) return -1;
    g_tex[handle].asset = asset;   /* for GetData */
    *width = g_tex[handle].width;
    *height = g_tex[handle].height;
    return handle;
}

void mgrt_texture_size(int32_t handle, int32_t *width, int32_t *height)
{
    if (handle < 0 || handle >= MGRT_MAX_TEXTURES || !g_tex[handle].used) {
        *width = *height = 0;
        return;
    }
    *width = g_tex[handle].width;
    *height = g_tex[handle].height;
}

/* --- fonts (docs/package-format.md, type 2) ------------------------------------------------ */

#define MGRT_MAX_FONTS 64

typedef struct {
    int32_t  line_spacing;
    float    spacing;
    uint32_t default_char;
    uint32_t glyph_count;
    uint32_t texture_offset;
    uint32_t texture_size;
} MgrtFontAsset;

typedef struct {
    uint32_t character;
    int32_t  bounds[4];
    int32_t  cropping[4];
    float    kerning[3];
} MgrtGlyph;

static struct {
    void   *block;
    int32_t texture;
} g_fonts[MGRT_MAX_FONTS];

/* Loads a font asset; its atlas becomes a texture (mgrt_font_texture). Returns a handle or -1. */
int32_t mgrt_font_load(int32_t asset, int32_t *line_spacing, float *spacing, int32_t *default_char, int32_t *glyph_count)
{
    const MgrtFontAsset *f;
    uint32_t size;
    void    *block;
    int32_t  i;

    if (mgrt_package_type(asset) != MGRT_ASSET_FONT) return -1;
    for (i = 0; i < MGRT_MAX_FONTS && g_fonts[i].block != NULL; i++) {}
    if (i == MGRT_MAX_FONTS) return -1;
    block = mgrt_package_read(asset, &size);
    if (block == NULL) return -1;
    f = (const MgrtFontAsset *)block;
    g_fonts[i].texture = register_texture((const MgrtTextureAsset *)((uint8_t *)block + f->texture_offset), NULL);
    if (g_fonts[i].texture < 0) {
        free(block);
        return -1;
    }
    g_fonts[i].block = block;
    *line_spacing = f->line_spacing;
    *spacing = f->spacing;
    *default_char = f->default_char == 0xFFFFFFFFu ? -1 : (int32_t)f->default_char;
    *glyph_count = (int32_t)f->glyph_count;
    return i;
}

int32_t mgrt_font_texture(int32_t font)
{
    return (font >= 0 && font < MGRT_MAX_FONTS && g_fonts[font].block != NULL) ? g_fonts[font].texture : -1;
}

void mgrt_font_glyph(int32_t font, int32_t index, int32_t *character,
                   int32_t *bx, int32_t *by, int32_t *bw, int32_t *bh,
                   int32_t *cx, int32_t *cy, int32_t *cw, int32_t *ch,
                   float *left, float *width, float *right)
{
    const MgrtFontAsset *f = (const MgrtFontAsset *)g_fonts[font].block;
    const MgrtGlyph     *g = (const MgrtGlyph *)(f + 1) + index;

    *character = (int32_t)g->character;
    *bx = g->bounds[0]; *by = g->bounds[1]; *bw = g->bounds[2]; *bh = g->bounds[3];
    *cx = g->cropping[0]; *cy = g->cropping[1]; *cw = g->cropping[2]; *ch = g->cropping[3];
    *left = g->kerning[0]; *width = g->kerning[1]; *right = g->kerning[2];
}

void mgrt_font_unload(int32_t font)
{
    if (font < 0 || font >= MGRT_MAX_FONTS || g_fonts[font].block == NULL) return;
    mgrt_gfx_texture_unload(g_tex[g_fonts[font].texture].plat);
    g_tex[g_fonts[font].texture].used = false;
    free(g_fonts[font].block);
    g_fonts[font].block = NULL;
}

void mgrt_texture_unload(int32_t handle)
{
    if (handle < 0 || handle >= MGRT_MAX_TEXTURES || !g_tex[handle].used) return;
    if (g_tex[handle].paged) {
        int32_t k, n = g_tex[handle].cols * g_tex[handle].rows;
        if (g_tex[handle].reduced1 > 0) mgrt_texture_unload(g_tex[handle].reduced1 - 1);
        for (k = 0; k < n; k++) mgrt_texture_unload(g_tex[handle].page[k]);
        free(g_tex[handle].page);
        free(g_tex[handle].page_offset);
        free(g_tex[handle].page_size);
        g_tex[handle].used = false;
        return;
    }
    mgrt_gfx_texture_unload(g_tex[handle].plat);
    free(g_tex[handle].block);
    free(g_tex[handle].rgba);
    g_tex[handle].rgba = NULL;
    g_tex[handle].used = false;
}

/* --- textures the game creates (Texture2D(GraphicsDevice, w, h), SetData, GetData) -------- */

static uint32_t next_pow2(uint32_t v)
{
    uint32_t p = 1;
    while (p < v) p <<= 1;
    return p;
}

static uint16_t to5(uint8_t v) { return (uint16_t)((v * 31 + 127) / 255); }
static uint16_t to6(uint8_t v) { return (uint16_t)((v * 63 + 127) / 255); }
static uint16_t to4(uint8_t v) { return (uint16_t)((v * 15 + 127) / 255); }

/* Builds the texture asset of a created texture in the platform's format and hands it over:
 * update in place when possible, else a new platform texture. Stored sides are padded to the
 * platform's rules by repeating the last column and row (no fringe when filtered). */
static bool upload_created(MgrtTex *t)
{
    MgrtTextureCaps    caps;
    MgrtTextureAsset  *head;
    uint32_t           sw = (uint32_t)t->width, sh = (uint32_t)t->height, x, y, bpp;
    uint8_t            format;
    bool               translucent = false, holes = false, ok;

    mgrt_gfx_texture_caps(&caps);
    if (caps.pow2) { sw = next_pow2(sw); sh = next_pow2(sh); }
    if (sw < caps.min_size) sw = caps.min_size;
    if (sh < caps.min_size) sh = caps.min_size;
    if (caps.rgba8) format = MGRT_TEX_RGBA8;
    else {
        for (y = 0; y < (uint32_t)(t->width * t->height); y++) {
            uint8_t a = t->rgba[y * 4 + 3];
            if (a == 0) holes = true;
            else if (a != 255) translucent = true;
        }
        format = translucent ? MGRT_TEX_ARGB4444 : holes ? MGRT_TEX_ARGB1555 : MGRT_TEX_RGB565;
    }
    bpp = format == MGRT_TEX_RGBA8 ? 4u : 2u;
    head = (MgrtTextureAsset *)malloc(sizeof(MgrtTextureAsset) + sw * sh * bpp);
    if (head == NULL) return false;
    memset(head, 0, sizeof(*head));
    head->stored_width = (uint16_t)sw;
    head->stored_height = (uint16_t)sh;
    head->content_width = head->width = (uint16_t)t->width;
    head->content_height = head->height = (uint16_t)t->height;
    head->format = format;
    for (y = 0; y < sh; y++) {
        const uint32_t sy = y < (uint32_t)t->height ? y : (uint32_t)t->height - 1;
        for (x = 0; x < sw; x++) {
            const uint32_t sx = x < (uint32_t)t->width ? x : (uint32_t)t->width - 1;
            const uint8_t *c = t->rgba + (sy * (uint32_t)t->width + sx) * 4;
            if (bpp == 4) memcpy((uint8_t *)(head + 1) + (y * sw + x) * 4, c, 4);
            else {
                uint16_t v;
                if (format == MGRT_TEX_RGB565) v = (uint16_t)(to5(c[0]) << 11 | to6(c[1]) << 5 | to5(c[2]));
                else if (format == MGRT_TEX_ARGB1555) v = (uint16_t)((c[3] >= 128 ? 0x8000 : 0) | to5(c[0]) << 10 | to5(c[1]) << 5 | to5(c[2]));
                else v = (uint16_t)(to4(c[3]) << 12 | to4(c[0]) << 8 | to4(c[1]) << 4 | to4(c[2]));
                ((uint16_t *)(head + 1))[y * sw + x] = v;
            }
        }
    }
    ok = t->plat != MGRT_NONE32 && mgrt_gfx_texture_update(t->plat, head);
    if (!ok) {
        if (t->plat != MGRT_NONE32) mgrt_gfx_texture_unload(t->plat);
        t->plat = mgrt_gfx_texture_load(head);
        ok = t->plat != MGRT_NONE32;
    }
    t->us = (float)t->width / (float)sw;
    t->vs = (float)t->height / (float)sh;
    free(head);
    return ok;
}

/* new Texture2D(device, width, height): transparent black. Returns the handle or -1. */
int32_t mgrt_texture_create(int32_t width, int32_t height)
{
    MgrtTextureCaps caps;
    int32_t         i;

    mgrt_gfx_texture_caps(&caps);
    if (width <= 0 || height <= 0 || width > caps.max_size || height > caps.max_size) return -1;
    for (i = 0; i < MGRT_MAX_TEXTURES && g_tex[i].used; i++) {}
    if (i == MGRT_MAX_TEXTURES) {
        mgrt_plat_log("mgrt: more than 256 textures\n");
        return -1;
    }
    memset(&g_tex[i], 0, sizeof(g_tex[i]));
    g_tex[i].used = true;
    g_tex[i].asset = -1;
    g_tex[i].plat = MGRT_NONE32;
    g_tex[i].width = width;
    g_tex[i].height = height;
    g_tex[i].rgba = (uint8_t *)calloc((size_t)width * (size_t)height, 4);
    if (g_tex[i].rgba == NULL || !upload_created(&g_tex[i])) {
        free(g_tex[i].rgba);
        g_tex[i].rgba = NULL;
        g_tex[i].used = false;
        return -1;
    }
    return i;
}

/* A created texture with these RGBA pixels (the core's own: mgrt_cube.c's sphere maps). */
int32_t mgrt_texture_create_rgba(int32_t width, int32_t height, const uint8_t *rgba)
{
    int32_t h = mgrt_texture_create(width, height);
    if (h < 0) return -1;
    memcpy(g_tex[h].rgba, rgba, (size_t)width * (size_t)height * 4u);
    if (!upload_created(&g_tex[h])) {
        mgrt_texture_unload(h);
        return -1;
    }
    return h;
}

void mgrt_texture_release(uint32_t handle)
{
    mgrt_texture_unload((int32_t)handle);
}

/* new RenderTarget2D(device, width, height): a texture the platform renders into. */
int32_t mgrt_texture_create_target(int32_t width, int32_t height)
{
    MgrtTextureCaps caps;
    uint16_t        sw = 0, sh = 0;
    uint32_t        plat;
    int32_t         i;

    mgrt_gfx_texture_caps(&caps);
    if (width <= 0 || height <= 0 || width > caps.max_size || height > caps.max_size) return -1;
    for (i = 0; i < MGRT_MAX_TEXTURES && g_tex[i].used; i++) {}
    if (i == MGRT_MAX_TEXTURES) return -1;
    plat = mgrt_gfx_target_create(width, height, &sw, &sh);
    if (plat == MGRT_NONE32) return -1;
    memset(&g_tex[i], 0, sizeof(g_tex[i]));
    g_tex[i].used = true;
    g_tex[i].asset = -1;
    g_tex[i].plat = plat;
    g_tex[i].target = true;
    g_tex[i].width = width;
    g_tex[i].height = height;
    g_tex[i].us = (float)width / (float)sw;
    g_tex[i].vs = (float)height / (float)sh;
    return i;
}

bool mgrt_texture_target_info(int32_t handle, uint32_t *plat, int *width, int *height)
{
    if (handle < 0 || handle >= MGRT_MAX_TEXTURES || !g_tex[handle].used || !g_tex[handle].target) return false;
    *plat = g_tex[handle].plat;
    *width = g_tex[handle].width;
    *height = g_tex[handle].height;
    return true;
}

/* Bytes per element of a T[] the game passes (Color, uint, byte, ...). */
static uint32_t element_size(System_Array *data)
{
    return il2c_sizeof__(data->elementType__);
}

/* SetData: `count` elements of `data` from `start` into the rectangle. Returns 0, or -1 when
 * the sizes do not match (ArgumentException), -2 for a texture loaded from content. */
int32_t mgrt_texture_set_data(int32_t handle, int32_t x, int32_t y, int32_t w, int32_t h,
                              System_Array *data, int32_t start, int32_t count)
{
    MgrtTex  *t;
    uint32_t  size, row;
    uint8_t  *from;

    if (handle < 0 || handle >= MGRT_MAX_TEXTURES || !g_tex[handle].used || data == NULL) return -1;
    t = &g_tex[handle];
    if (t->rgba == NULL) return -2;
    size = element_size(data);
    if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > t->width || y + h > t->height ||
        start < 0 || count < 0 || (intptr_t)start + count > data->Length ||
        (uint32_t)count * size != (uint32_t)w * (uint32_t)h * 4u)
        return -1;
    from = (uint8_t *)il2c_array_item0ptr__(data) + (size_t)start * size;
    for (row = 0; row < (uint32_t)h; row++) {
        uint8_t *dst = t->rgba + (((uint32_t)y + row) * (uint32_t)t->width + (uint32_t)x) * 4;
        memcpy(dst, from + row * (uint32_t)w * 4u, (size_t)w * 4);
        if (MGRT_BIG_ENDIAN && size == 4) mgrt_swap32s(dst, (uint32_t)w);   /* Color, uint: A, B, G, R */
    }
    return upload_created(t) ? 0 : -3;
}

/* The RGBA bytes of pixel (x, y) of a content texture block (stored formats 1..4). */
static void decode_pixel(const MgrtTextureAsset *a, uint32_t x, uint32_t y, uint8_t *out)
{
    const uint8_t *p = (const uint8_t *)(a + 1);
    uint16_t       v;
    if (a->format == MGRT_TEX_RGBA8) {
        memcpy(out, p + (y * a->stored_width + x) * 4, 4);
        return;
    }
    v = ((const uint16_t *)p)[y * a->stored_width + x];
    switch (a->format) {
    case MGRT_TEX_RGB565:
        out[0] = (uint8_t)(((v >> 11) & 31) * 255 / 31); out[1] = (uint8_t)(((v >> 5) & 63) * 255 / 63);
        out[2] = (uint8_t)((v & 31) * 255 / 31); out[3] = 255;
        break;
    case MGRT_TEX_ARGB1555:
        out[0] = (uint8_t)(((v >> 10) & 31) * 255 / 31); out[1] = (uint8_t)(((v >> 5) & 31) * 255 / 31);
        out[2] = (uint8_t)((v & 31) * 255 / 31); out[3] = (v & 0x8000) ? 255 : 0;
        break;
    default:
        out[0] = (uint8_t)(((v >> 8) & 15) * 17); out[1] = (uint8_t)(((v >> 4) & 15) * 17);
        out[2] = (uint8_t)((v & 15) * 17); out[3] = (uint8_t)((v >> 12) * 17);
        break;
    }
}

/* GetData: the rectangle into `count` elements of `data` from `start`. Content textures are
 * read back from the package (as baked for this platform: 16-bit colours on the Dreamcast).
 * Returns 0, -1 for mismatching sizes, -2 when the pixels are not available (paged texture). */
static int32_t get_data(int32_t handle, int32_t x, int32_t y, int32_t w, int32_t h,
                        System_Array *data, int32_t start, int32_t count);

int32_t mgrt_texture_get_data(int32_t handle, int32_t x, int32_t y, int32_t w, int32_t h,
                              System_Array *data, int32_t start, int32_t count)
{
    const int32_t r = get_data(handle, x, y, w, h, data, start, count);
    /* RGBA bytes into Color or uint elements: native words (A, B, G, R in memory on big-endian) */
    if (MGRT_BIG_ENDIAN && r == 0 && element_size(data) == 4)
        mgrt_swap32s((uint8_t *)il2c_array_item0ptr__(data) + (size_t)start * 4u, (uint32_t)count);
    return r;
}

static int32_t get_data(int32_t handle, int32_t x, int32_t y, int32_t w, int32_t h,
                        System_Array *data, int32_t start, int32_t count)
{
    MgrtTex  *t;
    uint32_t  size, row, col;
    uint8_t  *to;

    if (handle < 0 || handle >= MGRT_MAX_TEXTURES || !g_tex[handle].used || data == NULL) return -1;
    t = &g_tex[handle];
    size = element_size(data);
    if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > t->width || y + h > t->height ||
        start < 0 || count < 0 || (intptr_t)start + count > data->Length ||
        (uint32_t)count * size != (uint32_t)w * (uint32_t)h * 4u)
        return -1;
    to = (uint8_t *)il2c_array_item0ptr__(data) + (size_t)start * size;
    if (t->rgba != NULL) {
        for (row = 0; row < (uint32_t)h; row++)
            memcpy(to + row * (uint32_t)w * 4u, t->rgba + (((uint32_t)y + row) * (uint32_t)t->width + (uint32_t)x) * 4, (size_t)w * 4);
        return 0;
    }
    if (t->target) {
        uint8_t *all = (uint8_t *)malloc((size_t)t->width * (size_t)t->height * 4u);
        if (all == NULL) return -2;
        if (!mgrt_gfx_target_read(t->plat, all, t->width, t->height)) { free(all); return -2; }
        for (row = 0; row < (uint32_t)h; row++)
            memcpy(to + row * (uint32_t)w * 4u, all + (((uint32_t)y + row) * (uint32_t)t->width + (uint32_t)x) * 4, (size_t)w * 4);
        free(all);
        return 0;
    }
    if (t->paged || t->asset < 0) return -2;
    {
        uint32_t                bytes;
        const MgrtTextureAsset *a = (const MgrtTextureAsset *)mgrt_package_read(t->asset, &bytes);
        if (a == NULL) return -2;
        /* content may be stored smaller than the game's size (scaled for the platform) */
        for (row = 0; row < (uint32_t)h; row++)
            for (col = 0; col < (uint32_t)w; col++) {
                uint32_t sx = ((uint32_t)x + col) * a->content_width / (uint32_t)t->width;
                uint32_t sy = ((uint32_t)y + row) * a->content_height / (uint32_t)t->height;
                decode_pixel(a, sx, sy, to + (row * (uint32_t)w + col) * 4);
            }
        free((void *)a);
    }
    return 0;
}

/* --- SpriteBatch ------------------------------------------------------------------------- */

#ifndef MGRT_SB_MAX
#define MGRT_SB_MAX 2048
#endif

/* XNA SpriteSortMode */
enum { SORT_DEFERRED = 0, SORT_IMMEDIATE = 1, SORT_TEXTURE = 2, SORT_BACK_TO_FRONT = 3, SORT_FRONT_TO_BACK = 4 };

typedef struct {
    int32_t  tex;
    float    key;
    float    xy[8];   /* TL, TR, BR, BL in back buffer pixels, before the matrix */
    float    uv[8];
    uint32_t rgba;
} MgrtSprite;

static MgrtSprite  g_sprites[MGRT_SB_MAX];
static uint16_t  g_order[MGRT_SB_MAX], g_order_tmp[MGRT_SB_MAX];
static uint32_t  g_count;
static int32_t   g_sort, g_blend;
static bool      g_linear, g_wrap;
static float     g_m[16];
static float     g_vp_x, g_vp_y;   /* viewport offset of the current flush */

/* `matrix` is an XNA Matrix (16 floats, M11..M44) or NULL for the identity. */
void mgrt_sb_begin(int32_t sort_mode, int32_t blend, int32_t linear, int32_t wrap, const float *matrix)
{
    static const float identity[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    g_sort = sort_mode;
    g_blend = blend;
    g_linear = linear != 0;
    g_wrap = wrap != 0;
    memcpy(g_m, matrix != NULL ? matrix : identity, sizeof(g_m));
    g_count = 0;
}

static void draw_sprite(const MgrtSprite *s)
{
    float xy[8];
    int   i;
    const MgrtTex *t = (s->tex >= 0 && s->tex < MGRT_MAX_TEXTURES && g_tex[s->tex].used) ? &g_tex[s->tex] : NULL;

    for (i = 0; i < 4; i++) {
        const float x = s->xy[i * 2], y = s->xy[i * 2 + 1];
        /* XNA: row vector times matrix */
        const float tx = x * g_m[0] + y * g_m[4] + g_m[12] + g_vp_x;
        const float ty = x * g_m[1] + y * g_m[5] + g_m[13] + g_vp_y;
        mgrt_core_to_screen(tx, ty, &xy[i * 2], &xy[i * 2 + 1]);
    }
    mgrt_gfx_draw_quad(t != NULL ? t->plat : MGRT_NONE32, xy, s->uv, s->rgba);
}

/* Stable merge sort of g_order by key. */
static void sort_sprites(void)
{
    uint32_t width, i;
    uint16_t *a = g_order, *b = g_order_tmp, *t;

    for (width = 1; width < g_count; width *= 2) {
        for (i = 0; i < g_count; i += 2 * width) {
            uint32_t l = i, m = i + width < g_count ? i + width : g_count;
            uint32_t r = m, e = i + 2 * width < g_count ? i + 2 * width : g_count, k = i;
            while (l < m && r < e)
                b[k++] = g_sprites[a[r]].key < g_sprites[a[l]].key ? a[r++] : a[l++];
            while (l < m) b[k++] = a[l++];
            while (r < e) b[k++] = a[r++];
        }
        t = a; a = b; b = t;
    }
    if (a != g_order) memcpy(g_order, a, g_count * sizeof(uint16_t));
}

/* MonoGame's SpriteBatch projects with the viewport that is set when the batch is drawn
 * (End, or each Draw in Immediate mode): sprite coordinates are relative to its top left
 * corner, and nothing is drawn outside it or outside the back buffer. */
static void set_viewport(void)
{
    int   x, y, w, h, bw, bh, cx, cy, cw, ch;
    float sx0, sy0, sx1, sy1;

    mgrt_core_get_viewport(&x, &y, &w, &h);
    mgrt_core_target_size(&bw, &bh);
    g_vp_x = (float)x;
    g_vp_y = (float)y;
    if (x < 0) { w += x; x = 0; }
    if (y < 0) { h += y; y = 0; }
    if (x + w > bw) w = bw - x;
    if (y + h > bh) h = bh - y;
    /* RasterizerState.ScissorTestEnable: also inside GraphicsDevice.ScissorRectangle */
    if (mgrt_core_get_scissor(&cx, &cy, &cw, &ch)) {
        const int x1 = x + w < cx + cw ? x + w : cx + cw, y1 = y + h < cy + ch ? y + h : cy + ch;
        if (cx > x) x = cx;
        if (cy > y) y = cy;
        w = x1 - x;
        h = y1 - y;
    }
    if (w < 0) w = 0;
    if (h < 0) h = 0;
    mgrt_core_to_screen((float)x, (float)y, &sx0, &sy0);
    mgrt_core_to_screen((float)(x + w), (float)(y + h), &sx1, &sy1);
    mgrt_gfx_set_clip((int)(sx0 + 0.5f), (int)(sy0 + 0.5f), (int)(sx1 + 0.5f), (int)(sy1 + 0.5f));
}

void mgrt_core_apply_clip(void)
{
    set_viewport();
}

static void flush(void)
{
    uint32_t i;

    if (g_count == 0) return;
    mgrt_core_open_frame();
    mgrt_gfx_set_state(g_blend, g_linear, g_wrap);
    set_viewport();
    for (i = 0; i < g_count; i++) g_order[i] = (uint16_t)i;
    if (g_sort == SORT_TEXTURE || g_sort == SORT_BACK_TO_FRONT || g_sort == SORT_FRONT_TO_BACK)
        sort_sprites();
    for (i = 0; i < g_count; i++) draw_sprite(&g_sprites[g_order[i]]);
    g_count = 0;
}

/* Adds one sprite: corners xy (top left, top right, bottom right, bottom left), texture
 * coordinates over the texture's width/height. */
static void add_sprite(int32_t tex, const float *xy, float u0, float v0, float u1, float v1, uint32_t rgba, float key)
{
    MgrtSprite *s;
    float       us = 1.0f, vs = 1.0f;

    if (g_count == MGRT_SB_MAX) flush();
    s = &g_sprites[g_count++];
    s->tex = tex;
    s->key = g_sort == SORT_TEXTURE ? (float)tex : key;
    memcpy(s->xy, xy, sizeof(s->xy));
    if (tex >= 0 && tex < MGRT_MAX_TEXTURES && g_tex[tex].used) {
        us = g_tex[tex].us;
        vs = g_tex[tex].vs;
    }
    s->uv[0] = u0 * us; s->uv[1] = v0 * vs;
    s->uv[2] = u1 * us; s->uv[3] = v0 * vs;
    s->uv[4] = u1 * us; s->uv[5] = v1 * vs;
    s->uv[6] = u0 * us; s->uv[7] = v1 * vs;
    s->rgba = rgba;
    if (g_sort == SORT_IMMEDIATE) flush();
}

/* A sprite of a paged texture: one sprite per page its source rectangle covers, each with the
 * part of the quad that shows that page (the quad is a parallelogram, so the corners are
 * interpolated along its edges; this holds for rotated and flipped sprites too). */
static void add_paged(MgrtTex *t, const float *xy, float u0, float v0, float u1, float v1, uint32_t rgba, float key)
{
    const float px0 = (u0 < u1 ? u0 : u1) * (float)t->width, py0 = (v0 < v1 ? v0 : v1) * (float)t->height;
    const float px1 = (u0 < u1 ? u1 : u0) * (float)t->width, py1 = (v0 < v1 ? v1 : v0) * (float)t->height;
    const float du = u1 - u0, dv = v1 - v0;
    int         c0 = (int)(px0 / (float)t->page_w), r0 = (int)(py0 / (float)t->page_h);
    int         c1 = (int)((px1 - 0.001f) / (float)t->page_w), r1 = (int)((py1 - 0.001f) / (float)t->page_h);
    int         col, row;

    if (c0 >= t->cols) c0 = t->cols - 1;
    if (r0 >= t->rows) r0 = t->rows - 1;
    if (c1 >= t->cols) c1 = t->cols - 1;
    if (r1 >= t->rows) r1 = t->rows - 1;
    if (c1 < c0) c1 = c0;
    if (r1 < r0) r1 = r0;
    for (row = r0; row <= r1; row++)
        for (col = c0; col <= c1; col++) {
            const int32_t page = paged_page(t, col, row);
            const float   ox0 = (float)(col * t->page_w), oy0 = (float)(row * t->page_h);
            float         qx0 = px0 > ox0 ? px0 : ox0, qx1 = px1 < ox0 + (float)t->page_w ? px1 : ox0 + (float)t->page_w;
            float         qy0 = py0 > oy0 ? py0 : oy0, qy1 = py1 < oy0 + (float)t->page_h ? py1 : oy0 + (float)t->page_h;
            float         a0, a1, b0, b1, pw, ph, sub[8];
            int           i;
            if (page < 0) continue;
            /* the part's place along the quad's edges: 0 at u0/v0, 1 at u1/v1 */
            a0 = du != 0.0f ? (qx0 / (float)t->width - u0) / du : 0.0f;
            a1 = du != 0.0f ? (qx1 / (float)t->width - u0) / du : 1.0f;
            b0 = dv != 0.0f ? (qy0 / (float)t->height - v0) / dv : 0.0f;
            b1 = dv != 0.0f ? (qy1 / (float)t->height - v0) / dv : 1.0f;
            if (a0 > a1) { const float k = a0; a0 = a1; a1 = k; }
            if (b0 > b1) { const float k = b0; b0 = b1; b1 = k; }
            for (i = 0; i < 4; i++) {
                const float a = (i == 1 || i == 2) ? a1 : a0, b = i >= 2 ? b1 : b0;
                sub[i * 2] = xy[0] + a * (xy[2] - xy[0]) + b * (xy[6] - xy[0]);
                sub[i * 2 + 1] = xy[1] + a * (xy[3] - xy[1]) + b * (xy[7] - xy[1]);
            }
            pw = (float)g_tex[page].width;
            ph = (float)g_tex[page].height;
            add_sprite(page, sub, ((u0 + a0 * du) * (float)t->width - ox0) / pw, ((v0 + b0 * dv) * (float)t->height - oy0) / ph,
                       ((u0 + a1 * du) * (float)t->width - ox0) / pw, ((v0 + b1 * dv) * (float)t->height - oy0) / ph, rgba, key);
        }
}

/* One sprite, after SpriteBatch.DrawInternal: destination x, y, w, h, origin (already scaled),
 * rotation, texture coordinates over the texture's width/height (already flipped), the XNA
 * packed colour (0xAABBGGRR) and the layer depth. */
void mgrt_sb_draw(int32_t tex, float x, float y, float w, float h, float ox, float oy, float rotation,
                float u0, float v0, float u1, float v1, uint32_t color, float depth)
{
    float          xy[8], key;
    const uint32_t rgba = ((color & 0xFFu) << 24) | (((color >> 8) & 0xFFu) << 16) | (((color >> 16) & 0xFFu) << 8) | (color >> 24);

    switch (g_sort) {
    case SORT_FRONT_TO_BACK: key = depth; break;
    case SORT_BACK_TO_FRONT: key = -depth; break;
    default:                 key = 0.0f; break;
    }

    if (rotation == 0.0f) {
        /* SpriteBatchItem.Set(x - origin.X, y - origin.Y, w, h, ...) */
        const float l = x - ox, t = y - oy;
        xy[0] = l;     xy[1] = t;
        xy[2] = l + w; xy[3] = t;
        xy[4] = l + w; xy[5] = t + h;
        xy[6] = l;     xy[7] = t + h;
    } else {
        /* SpriteBatchItem.Set(x, y, -origin.X, -origin.Y, w, h, sin, cos, ...); like MonoGame,
         * sin and cos in double precision, then rounded to float. */
        const float sn = (float)sin((double)rotation), cs = (float)cos((double)rotation);
        const float dx = -ox, dy = -oy;
        xy[0] = x + dx * cs - dy * sn;             xy[1] = y + dx * sn + dy * cs;
        xy[2] = x + (dx + w) * cs - dy * sn;       xy[3] = y + (dx + w) * sn + dy * cs;
        xy[4] = x + (dx + w) * cs - (dy + h) * sn; xy[5] = y + (dx + w) * sn + (dy + h) * cs;
        xy[6] = x + dx * cs - (dy + h) * sn;       xy[7] = y + dx * sn + (dy + h) * cs;
    }

    if (tex >= 0 && tex < MGRT_MAX_TEXTURES && g_tex[tex].used && g_tex[tex].paged)
        add_paged(&g_tex[tex], xy, u0, v0, u1, v1, rgba, key);
    else
        add_sprite(tex, xy, u0, v0, u1, v1, rgba, key);
}

void mgrt_sb_end(void)
{
    flush();
}

/* The copy of a paged texture for 3D: sampled from the pages (nearest), scaled by a power of
 * two so that it fits the platform. Made on first use; -1 if it cannot be made. */
static int32_t reduce_paged(int32_t handle)
{
    MgrtTex        *t = &g_tex[handle];
    MgrtTextureCaps caps;
    int32_t         scale = 1, w, h, i, col, row;
    uint8_t        *rgba;

    mgrt_gfx_texture_caps(&caps);
    while (t->width / scale > caps.max_size || t->height / scale > caps.max_size) scale *= 2;
    w = t->width / scale;
    h = t->height / scale;
    rgba = (uint8_t *)malloc((size_t)w * (size_t)h * 4u);
    if (rgba == NULL) return -1;
    for (row = 0; row < t->rows; row++)
        for (col = 0; col < t->cols; col++) {
            const int32_t k = row * t->cols + col;
            const MgrtTextureAsset *a = (const MgrtTextureAsset *)mgrt_package_read_range(t->asset, t->page_offset[k], t->page_size[k]);
            const int32_t x0 = col * t->page_w, y0 = row * t->page_h;
            int32_t rx, ry;
            if (a == NULL) { free(rgba); return -1; }
            for (ry = 0; ry < h; ry++) {
                const int32_t gy = ry * scale + scale / 2 - y0;
                if (gy < 0 || gy >= a->height) continue;
                for (rx = 0; rx < w; rx++) {
                    const int32_t gx = rx * scale + scale / 2 - x0;
                    if (gx < 0 || gx >= a->width) continue;
                    decode_pixel(a, (uint32_t)gx * a->content_width / a->width, (uint32_t)gy * a->content_height / a->height,
                                 rgba + ((size_t)ry * (size_t)w + (size_t)rx) * 4u);
                }
            }
            free((void *)a);
        }
    for (i = 0; i < MGRT_MAX_TEXTURES && g_tex[i].used; i++) {}
    if (i == MGRT_MAX_TEXTURES) { free(rgba); return -1; }
    memset(&g_tex[i], 0, sizeof(g_tex[i]));
    g_tex[i].used = true;
    g_tex[i].asset = -1;
    g_tex[i].plat = MGRT_NONE32;
    g_tex[i].width = w;
    g_tex[i].height = h;
    g_tex[i].rgba = rgba;
    if (!upload_created(&g_tex[i])) { free(rgba); g_tex[i].rgba = NULL; g_tex[i].used = false; return -1; }
    free(rgba);           /* not changed by SetData: the platform's copy is enough */
    g_tex[i].rgba = NULL;
    return i;
}

/* The platform texture of a handle for 3D drawing and the scale from the game's texture
 * coordinates to the stored ones. A paged texture is drawn through a reduced copy. */
bool mgrt_texture_for_3d(int32_t handle, uint32_t *plat, float *us, float *vs)
{
    static bool warned;
    if (handle < 0 || handle >= MGRT_MAX_TEXTURES || !g_tex[handle].used) return false;
    if (g_tex[handle].paged) {
        if (g_tex[handle].reduced1 == 0) {
            const int32_t r = reduce_paged(handle);
            g_tex[handle].reduced1 = r >= 0 ? r + 1 : -1;   /* -1: failed, do not retry */
            if (r >= 0) mgrt_plat_log("mgrt: a texture larger than the platform's limit is drawn in 3D at a reduced size\n");
        }
        if (g_tex[handle].reduced1 <= 0) {
            if (!warned) mgrt_plat_log("mgrt: a paged texture cannot be drawn in 3D (no memory for a reduced copy)\n");
            warned = true;
            return false;
        }
        handle = g_tex[handle].reduced1 - 1;
    }
    *plat = g_tex[handle].plat;
    *us = g_tex[handle].us;
    *vs = g_tex[handle].vs;
    return true;
}
