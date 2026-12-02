/* TextureCube (framework/xna/Graphics/TextureCube.cs): six square RGBA8 faces kept here.
 *
 * A platform with cube maps (MgrtTextureCaps.cube_maps, the PC) gets them as they are when a
 * draw uses them. One without (the Dreamcast's PVR) gets a 2D sphere map made from them: a
 * world-space sphere map, the direction +Z in the middle and -Z on the rim, which the
 * platform samples at the per-vertex coordinates mgrt_env_sphere_uv gives. That is an
 * approximation: per-vertex coordinates, and directions near -Z crowd at the rim. */
#include <stdlib.h>
#include <string.h>

#include <il2c.h>

#include "mgrt_core.h"
#include "mgrt_platform.h"

/* mgrt_graphics.c */
int32_t mgrt_texture_create_rgba(int32_t width, int32_t height, const uint8_t *rgba);
void    mgrt_texture_release(uint32_t handle);
bool    mgrt_texture_for_3d(int32_t handle, uint32_t *plat, float *us, float *vs);

#include <sh4zam/shz_sh4zam.h>

#define MAX_CUBES 32
#define SPHERE_SIZE 128

typedef struct {
    bool     used, dirty;
    int      size;
    uint8_t *rgba;        /* 6 faces */
    uint32_t plat;        /* cube or sphere map texture */
    bool     is_cube;
} MgrtCube;

static MgrtCube g_cubes[MAX_CUBES];

static MgrtCube *cube(int32_t h)
{
    return h >= 0 && h < MAX_CUBES && g_cubes[h].used ? &g_cubes[h] : NULL;
}

int32_t mgrt_cube_create(int32_t size)
{
    int32_t i;
    if (size <= 0 || size > 1024) return -1;
    for (i = 0; i < MAX_CUBES && g_cubes[i].used; i++) {}
    if (i == MAX_CUBES) return -1;
    memset(&g_cubes[i], 0, sizeof(g_cubes[i]));
    g_cubes[i].rgba = (uint8_t *)calloc((size_t)size * (size_t)size * 6u, 4u);
    if (g_cubes[i].rgba == NULL) return -1;
    g_cubes[i].used = true;
    g_cubes[i].dirty = true;
    g_cubes[i].size = size;
    g_cubes[i].plat = MGRT_NONE32;
    return i;
}

void mgrt_cube_free(int32_t h)
{
    MgrtCube *c = cube(h);
    if (c == NULL) return;
    if (c->plat != MGRT_NONE32) {
        if (c->is_cube) mgrt_gfx_cube_unload(c->plat);
        else mgrt_gfx_texture_unload(c->plat);
    }
    free(c->rgba);
    c->used = false;
}

/* SetData/GetData of a face: `count` RGBA pixels (Color[] as bytes) from `start` of `data`
 * into or out of the rectangle x, y, w, h of `face`. */
int32_t mgrt_cube_data(int32_t h, int32_t face, int32_t x, int32_t y, int32_t w, int32_t hgt,
                       System_Array *data, int32_t start, int32_t set)
{
    MgrtCube *c = cube(h);
    int32_t   row;
    if (c == NULL || data == NULL || face < 0 || face > 5 || x < 0 || y < 0 || w <= 0 || hgt <= 0 ||
        x + w > c->size || y + hgt > c->size || start < 0 ||
        (int64_t)(start + w * hgt) * 4 > (int64_t)data->Length * il2c_sizeof__(data->elementType__))
        return -1;
    for (row = 0; row < hgt; row++) {
        uint8_t *face_row = c->rgba + (((size_t)face * (size_t)c->size + (size_t)(y + row)) * (size_t)c->size + (size_t)x) * 4u;
        uint8_t *array_row = (uint8_t *)il2c_array_item0ptr__(data) + ((size_t)start + (size_t)row * (size_t)w) * 4u;
        /* Color or uint elements are native words: A, B, G, R in memory on big-endian */
        const bool words = MGRT_BIG_ENDIAN && il2c_sizeof__(data->elementType__) == 4;
        if (set) {
            memcpy(face_row, array_row, (size_t)w * 4u);
            if (words) mgrt_swap32s(face_row, (uint32_t)w);
        } else {
            memcpy(array_row, face_row, (size_t)w * 4u);
            if (words) mgrt_swap32s(array_row, (uint32_t)w);
        }
    }
    if (set) c->dirty = true;
    return 0;
}

/* The texel of the cube in direction d, as GPUs pick it (OpenGL's face selection). */
static const uint8_t *sample(const MgrtCube *c, float dx, float dy, float dz)
{
    const float ax = dx < 0 ? -dx : dx, ay = dy < 0 ? -dy : dy, az = dz < 0 ? -dz : dz;
    float sc, tc, ma, s, t;
    int   face, px, py;
    if (ax >= ay && ax >= az) { ma = ax; face = dx >= 0 ? 0 : 1; sc = dx >= 0 ? -dz : dz; tc = -dy; }
    else if (ay >= az)        { ma = ay; face = dy >= 0 ? 2 : 3; sc = dx; tc = dy >= 0 ? dz : -dz; }
    else                      { ma = az; face = dz >= 0 ? 4 : 5; sc = dz >= 0 ? dx : -dx; tc = -dy; }
    if (ma <= 0.0f) ma = 1.0f;
    s = (sc / ma + 1.0f) * 0.5f;
    t = (tc / ma + 1.0f) * 0.5f;
    px = (int)(s * (float)c->size);
    py = (int)(t * (float)c->size);
    if (px >= c->size) px = c->size - 1;
    if (py >= c->size) py = c->size - 1;
    if (px < 0) px = 0;
    if (py < 0) py = 0;
    return c->rgba + (((size_t)face * (size_t)c->size + (size_t)py) * (size_t)c->size + (size_t)px) * 4u;
}

void mgrt_env_sphere_uv(const float *dir, float *u, float *v)
{
    float m = dir[0] * dir[0] + dir[1] * dir[1] + (dir[2] + 1.0f) * (dir[2] + 1.0f);
    m = m > 1e-6f ? 0.5f * shz_inv_sqrtf_fsrra(m) : 0.0f;   /* 1 / (2 |d + (0,0,1)|) */
    *u = dir[0] * m + 0.5f;
    *v = -dir[1] * m + 0.5f;
}

/* The sphere map: pixel (u, v) shows the direction the sphere's normal at that point
 * reflects (0, 0, -1) into, so mgrt_env_sphere_uv of that direction is (u, v). */
static bool make_sphere_map(MgrtCube *c)
{
    static uint8_t rgba[SPHERE_SIZE * SPHERE_SIZE * 4];
    int32_t        tex;
    int            x, y;
    for (y = 0; y < SPHERE_SIZE; y++)
        for (x = 0; x < SPHERE_SIZE; x++) {
            float nx = ((float)x + 0.5f) / SPHERE_SIZE * 2.0f - 1.0f;
            float ny = -(((float)y + 0.5f) / SPHERE_SIZE * 2.0f - 1.0f);
            float r2 = nx * nx + ny * ny, nz;
            if (r2 > 1.0f) {   /* outside the disc: its rim */
                const float k = shz_inv_sqrtf_fsrra(r2);
                nx *= k; ny *= k; r2 = 1.0f;
            }
            nz = 1.0f - r2 > 0.0f ? shz_sqrtf(1.0f - r2) : 0.0f;
            memcpy(rgba + ((size_t)y * SPHERE_SIZE + (size_t)x) * 4u,
                   sample(c, 2.0f * nz * nx, 2.0f * nz * ny, 2.0f * nz * nz - 1.0f), 4);
        }
    tex = mgrt_texture_create_rgba(SPHERE_SIZE, SPHERE_SIZE, rgba);
    if (tex < 0) return false;
    if (c->plat != MGRT_NONE32) mgrt_texture_release(c->plat);
    c->plat = (uint32_t)tex;
    return true;
}

/* For a draw: the platform's handle (a cube, or a core texture handle of a sphere map). */
bool mgrt_cube_for_3d(int32_t h, uint32_t *plat, bool *is_cube)
{
    MgrtCube       *c = cube(h);
    MgrtTextureCaps caps;
    if (c == NULL) return false;
    mgrt_gfx_texture_caps(&caps);
    if (c->dirty) {
        if (caps.cube_maps) {
            if (c->plat != MGRT_NONE32) mgrt_gfx_cube_unload(c->plat);
            c->plat = mgrt_gfx_cube_load(c->size, c->rgba);
            c->is_cube = true;
        } else {
            make_sphere_map(c);
            c->is_cube = false;
        }
        c->dirty = false;
    }
    if (c->plat == MGRT_NONE32) return false;
    *is_cube = c->is_cube;
    if (c->is_cube) {
        *plat = c->plat;
        return true;
    }
    {
        float us, vs;
        return mgrt_texture_for_3d((int32_t)c->plat, plat, &us, &vs);
    }
}
