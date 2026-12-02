/* 3D natives of the core: BasicEffect and GraphicsDevice.Draw*Primitives.
 *
 * framework/xna/Graphics/BasicEffect.cs computes the effect's parameters as MonoGame's
 * BasicEffect.OnApply does (EffectHelpers: premultiplied diffuse, emissive + ambient, fog
 * vector, inverse transpose of World, eye position) and hands them over at EffectPass.Apply.
 * AlphaTestEffect (AlphaTestEffect.cs) uses the same block without lighting, plus its alpha
 * test, which the platform applies per pixel; DualTextureEffect (DualTextureEffect.cs) adds a
 * second texture with a second set of texture coordinates.
 * The draw calls hand the vertex array with its layout. Here every vertex goes through what
 * MonoGame's BasicEffect vertex shaders compute (Lighting.fxh ComputeLights, three directional
 * lights, per-vertex lighting): position in clip space, diffuse colour, specular colour, fog
 * factor. Primitives are expanded to triangle or line lists, culled like the RasterizerState
 * says, and passed to the platform, which clips, rasterizes, textures and blends. */
#include <math.h>
#include <stdlib.h>
#include <string.h>

#include <il2c.h>

#include "mgrt_core.h"
#include "mgrt_platform.h"

/* sh4zam (https://github.com/gyrovorbis/sh4zam): the SH4's FTRV, FIPR and FSRRA on the
 * Dreamcast, its portable C back-end elsewhere. These are approximations (FIPR, FSRRA) where
 * the vertex shader stage allows them; specular powers stay exact (see spec_pow). */
#include <sh4zam/shz_sh4zam.h>
#define DOT3(ax, ay, az, bx, by, bz) shz_dot6f(ax, ay, az, bx, by, bz)

/* mgrt_graphics.c */
bool mgrt_texture_for_3d(int32_t handle, uint32_t *plat, float *us, float *vs);

/* The effect block (BasicEffect.cs, ApplyToNative): offsets of the float[]. */
enum {
    FX_WVP = 0,          /* 16: World * View * Projection */
    FX_WORLD = 16,       /* 16 */
    FX_WIT = 32,         /* 9: upper 3x3 of transpose(invert(World)) */
    FX_EYE = 41,         /* 3: eye position (invert(View).Translation) */
    FX_DIFFUSE = 44,     /* 4: rgb premultiplied by alpha, alpha */
    FX_EMISSIVE = 48,    /* 3: (emissive + ambient * diffuse) * alpha when lit */
    FX_SPECULAR = 51,    /* 3 */
    FX_SPECULAR_POWER = 54,
    FX_FLAGS = 55,       /* bit 0 lighting, 1 vertex colour, 2 texture, 3 fog */
    FX_FOG_VECTOR = 56,  /* 4 */
    FX_FOG_COLOR = 60,   /* 3 */
    FX_LIGHT_DIR = 63,   /* 3 x 3 */
    FX_LIGHT_DIFFUSE = 72,
    FX_LIGHT_SPECULAR = 81,
    FX_ALPHA_TEST = 90,  /* 4: AlphaTestEffect's vector (MgrtState3D.alpha_test) */
    FX_ALPHA_MODE = 94,  /* MGRT_ALPHA_TEST_* */
    FX_TEXTURE2 = 95,    /* DualTextureEffect's second texture: a handle, -1 none */
    FX_ENV_AMOUNT = 96,  /* EnvironmentMapEffect: EnvironmentMapAmount */
    FX_ENV_FRESNEL = 97, /* FresnelFactor, < 0: fresnel off */
    FX_ENV_SPECULAR = 98,/* 3: EnvironmentMapSpecular */
    FX_ENV_CUBE = 101,   /* the TextureCube (mgrt_cube.c handle), -1 none */
    FX_VIEW = 102,       /* 16: View (BasicEffect, FX_DIRECT) */
    FX_PROJECTION = 118, /* 16: Projection */
    FX_SIZE = 134,
};

#define FX_LIGHTING 1
#define FX_VERTEX_COLOR 2
#define FX_TEXTURE 4
#define FX_FOG 8
#define FX_DUAL 16
#define FX_SKINNED 32
#define FX_ENV 64
#define FX_DIRECT 128   /* BasicEffect: View and Projection are in the block */

/* mgrt_cube.c */
bool mgrt_cube_for_3d(int32_t h, uint32_t *plat, bool *is_cube);

static float   g_fx[FX_SIZE];
static int32_t g_fx_texture = -1;

static int  g_blend = MGRT_BLEND_OPAQUE, g_depth = MGRT_DEPTH_WRITE, g_cull = 2;
static bool g_linear = true, g_wrap = true;

/* EffectPass.Apply of a BasicEffect. */
void mgrt_3d_effect(System_Array *block, int32_t texture)
{
    if (block == NULL || block->Length < FX_SIZE) return;
    memcpy(g_fx, il2c_array_item0ptr__(block), sizeof(g_fx));
    g_fx_texture = texture;
}

/* GraphicsDevice states at a draw call. depth: MGRT_DEPTH_*; cull: 0 none, 1 clockwise faces,
 * 2 counter-clockwise faces (XNA's CullMode values). */
void mgrt_3d_state(int32_t blend, int32_t linear, int32_t wrap, int32_t depth, int32_t cull)
{
    g_blend = blend;
    g_linear = linear != 0;
    g_wrap = wrap != 0;
    g_depth = depth;
    g_cull = cull;
}

/* GraphicsDevice.SamplerStates[1] at a draw call (DualTextureEffect's second texture). */
static bool g_linear2 = true, g_wrap2 = true;

void mgrt_3d_sampler2(int32_t linear, int32_t wrap)
{
    g_linear2 = linear != 0;
    g_wrap2 = wrap != 0;
}

typedef struct {
    int32_t stride, position, color, texture, normal, texture2, blend_indices, blend_weights;
} Layout;

/* SkinnedEffect: 72 bones as 4x3 matrices (rows), and how many weights a vertex uses. */
#define MAX_BONES 72
static float g_bones[MAX_BONES * 12];
static int   g_weights_per_vertex = 4;

/* EffectPass.Apply of a SkinnedEffect, before mgrt_3d_effect. */
void mgrt_3d_bones(System_Array *bones, int32_t weights_per_vertex)
{
    if (bones == NULL || bones->Length < MAX_BONES * 12) return;
    memcpy(g_bones, il2c_array_item0ptr__(bones), sizeof(g_bones));
    g_weights_per_vertex = weights_per_vertex == 1 || weights_per_vertex == 2 ? weights_per_vertex : 4;
}

/* Per draw: the shaded vertices (each source vertex of a visible primitive once, in first-use
 * order), the source -> transformed index map, and the primitives as indices into the shaded
 * vertices. */
static MgrtVertex3D *g_shaded;
static int           g_shaded_cap;
static int32_t      *g_map;
static int           g_map_cap;
static uint32_t     *g_idx;
static int           g_idx_cap;

static float dot3(const float *a, const float *b) { return shz_dot6f(a[0], a[1], a[2], b[0], b[1], b[2]); }

/* 1/sqrt(x) for x > 0 (FSRRA) */
static inline float rsqrt(float x) { return shz_inv_sqrtf_fsrra(x); }

static void normalize3(float *v)
{
    const float d = dot3(v, v);
    if (d > 0.0f) {
        const float r = rsqrt(d);
        v[0] *= r; v[1] *= r; v[2] *= r;
    }
}

/* x^p for 0 < x; whole exponents up to 256 by squaring (BasicEffect's default is 16; powf is
 * a long software routine on the SH4). shz_powf is not used: its error grows with the exponent
 * (86% at 16, sh4zam's documentation), which changes the size of specular highlights. Other
 * exponents use libm's powf. */
static float g_pow_exp;
static int   g_pow_int = -1;
/* The square of the cosine below which x^power is under 1/1024 (a quarter of a step of an 8-bit
 * colour): there the highlight is not computed (no inverse square root, no power). Most of a
 * surface is outside its highlights. Set per draw. */
static float g_spec_min2;

static void spec_threshold(void)
{
    static float last_exp = -1.0f, last_min2;
    if (g_pow_exp != last_exp) {
        last_exp = g_pow_exp;
        last_min2 = g_pow_exp > 0.0f ? powf(1.0f / 1024.0f, 2.0f / g_pow_exp) : 0.0f;
    }
    g_spec_min2 = last_min2;
}

static float spec_pow(float x)
{
    if (g_pow_int >= 0) {
        float r = 1.0f, b = x;
        int   e = g_pow_int;
        while (e > 0) {
            if (e & 1) r *= b;
            b *= b;
            e >>= 1;
        }
        return r;
    }
    return powf(x, g_pow_exp);
}

/* lights with colour, and whether any of them has a specular colour (set per draw) */
static int  g_lights[3], g_light_count;
static bool g_light_specular[3], g_any_specular;

/* Lighting in object space (set per draw) when World is a rotation with a uniform scale: the
 * light directions and the eye are taken into the model's space once, so a vertex needs no
 * normal or world transform. worldN = normalize(n * WIT) = n * R / |n| for World = s R, so
 * dot(L, worldN) = dot(n, R L) / |n|, and the half vector maps the same way. */
static bool  g_objspace;
static float g_light_obj[3][3];   /* R L per light */
static float g_eye_obj[3];        /* the eye in model space */

static void setup_object_space(void)
{
    const float *w = g_fx + FX_WORLD;
    const float r0 = w[0] * w[0] + w[1] * w[1] + w[2] * w[2];
    const float r1 = w[4] * w[4] + w[5] * w[5] + w[6] * w[6];
    const float r2 = w[8] * w[8] + w[9] * w[9] + w[10] * w[10];
    const float d01 = w[0] * w[4] + w[1] * w[5] + w[2] * w[6];
    const float d02 = w[0] * w[8] + w[1] * w[9] + w[2] * w[10];
    const float d12 = w[4] * w[8] + w[5] * w[9] + w[6] * w[10];
    const float tol = r0 * 1e-4f;
    float inv, rows[3][3], e[3];
    int   i, k;

    g_objspace = r0 > 0.0f && fabsf(r1 - r0) <= tol && fabsf(r2 - r0) <= tol &&
                 fabsf(d01) <= tol && fabsf(d02) <= tol && fabsf(d12) <= tol &&
                 w[3] == 0.0f && w[7] == 0.0f && w[11] == 0.0f;
    if (!g_objspace) return;
    inv = shz_inv_sqrtf_fsrra(r0);   /* r0 > 0 */
    for (k = 0; k < 3; k++)
        for (i = 0; i < 3; i++) rows[k][i] = w[k * 4 + i] * inv;   /* R */
    for (i = 0; i < 3; i++) {
        const float *l = g_fx + FX_LIGHT_DIR + i * 3;
        for (k = 0; k < 3; k++) g_light_obj[i][k] = rows[k][0] * l[0] + rows[k][1] * l[1] + rows[k][2] * l[2];
    }
    /* eye: (E - T) * World^-1, World^-1 = World^T / s^2 */
    for (i = 0; i < 3; i++) e[i] = g_fx[FX_EYE + i] - w[12 + i];
    for (k = 0; k < 3; k++) g_eye_obj[k] = (w[k * 4] * e[0] + w[k * 4 + 1] * e[1] + w[k * 4 + 2] * e[2]) / r0;
}

/* set per draw: the effect's flags, and whether the vertex data is 4-byte aligned (floats are
 * read directly; memcpy calls otherwise) */
static int  g_flags;
static bool g_aligned;

static inline void load3(float *out, const uint8_t *at)
{
    if (g_aligned) {
        const float *f = (const float *)at;
        out[0] = f[0]; out[1] = f[1]; out[2] = f[2];
    } else {
        memcpy(out, at, sizeof(float) * 3);
    }
}

/* One vertex through the BasicEffect vertex shader. */
static float g_us2 = 1.0f, g_vs2 = 1.0f;   /* the second texture's scale (set per draw) */

/* MonoGame's Skin(): the weighted sum of the vertex's bones (4x3), applied to position (as a
 * point) and normal (as a direction, not normalized). */
static float g_skin[12];
static bool  g_skinned;   /* this vertex is skinned (set by skin_matrix) */

static void skin_matrix(const uint8_t *src, const Layout *l)
{
    const uint8_t *idx;
    float          w[4];
    int            i, k;
    g_skinned = (g_flags & FX_SKINNED) != 0 && l->blend_indices >= 0 && l->blend_weights >= 0;
    if (!g_skinned) return;
    idx = src + l->blend_indices;
    memcpy(w, src + l->blend_weights, sizeof(w));
    for (k = 0; k < 12; k++) g_skin[k] = 0.0f;
    for (i = 0; i < g_weights_per_vertex; i++) {
        const uint8_t bone = idx[MGRT_BIG_ENDIAN ? 3 - i : i];   /* Byte4: a packed uint, as Color */
        const float  *b = g_bones + (bone < MAX_BONES ? bone : 0) * 12;
        for (k = 0; k < 12; k++) g_skin[k] += b[k] * w[i];
    }
}

static void skin_point(float *p)
{
    const float *m = g_skin;
    const float  x = p[0], y = p[1], z = p[2];
    p[0] = x * m[0] + y * m[3] + z * m[6] + m[9];
    p[1] = x * m[1] + y * m[4] + z * m[7] + m[10];
    p[2] = x * m[2] + y * m[5] + z * m[8] + m[11];
}

static void skin_normal(float *n)
{
    const float *m = g_skin;
    const float  x = n[0], y = n[1], z = n[2];
    n[0] = x * m[0] + y * m[3] + z * m[6];
    n[1] = x * m[1] + y * m[4] + z * m[7];
    n[2] = x * m[2] + y * m[5] + z * m[8];
}

/* A vertex of a draw before it is lit: its clip-space position, which planes of the view it
 * is outside of, and where it comes from. A draw transforms all its vertices first, drops the
 * triangles nobody sees (facing away, or with all three vertices outside one plane), and
 * lights only the vertices of the others: lighting is most of a vertex's cost. */
typedef struct {
    float          x, y, z, w;
    const uint8_t *src;
    uint32_t       out;   /* bits: x < -w, x > w, y < -w, y > w, z < 0, z > w */
} PreVertex;

static PreVertex *g_pre;     /* the draw's transformed vertices */
static int32_t   *g_final;   /* transformed -> shaded index */

static void transform(const uint8_t *src, const Layout *l, PreVertex *o)
{
    float p[3] = { 0.0f, 0.0f, 0.0f };
    if (l->position >= 0) load3(p, src + l->position);
    skin_matrix(src, l);
    if (g_skinned) skin_point(p);
    {
        /* XMTRX holds World * View * Projection (loaded per draw). shz_mat4x4_t is column
         * major: XNA's rows are its columns, so XMTRX * v is XNA's v * M. */
        const shz_vec4_t c = shz_xmtrx_transform_vec4(shz_vec4_init(p[0], p[1], p[2], 1.0f));
        o->x = c.x; o->y = c.y; o->z = c.z; o->w = c.w;
    }
    o->src = src;
    o->out = (o->x < -o->w ? 1u : 0u) | (o->x > o->w ? 2u : 0u) | (o->y < -o->w ? 4u : 0u) | (o->y > o->w ? 8u : 0u) |
             (o->z < 0.0f ? 16u : 0u) | (o->z > o->w ? 32u : 0u);
}

/* The rest of BasicEffect's vertex shader for a vertex that is drawn. */
static void shade(const PreVertex *pre, const Layout *l, float us, float vs, MgrtVertex3D *o)
{
    const uint8_t *src = pre->src;
    const int flags = g_flags;
    float     p[3] = { 0.0f, 0.0f, 0.0f };
    int       i;

    if (l->position >= 0) load3(p, src + l->position);
    skin_matrix(src, l);
    if (g_skinned) skin_point(p);
    o->x = pre->x; o->y = pre->y; o->z = pre->z; o->w = pre->w;
    if (l->texture >= 0) {
        float uv[2];
        if (g_aligned) { uv[0] = ((const float *)(src + l->texture))[0]; uv[1] = ((const float *)(src + l->texture))[1]; }
        else memcpy(uv, src + l->texture, sizeof(uv));
        o->u = uv[0] * us;
        o->v = uv[1] * vs;
    } else {
        o->u = o->v = 0.0f;
    }
    o->u2 = o->v2 = 0.0f;
    if ((flags & FX_DUAL) != 0 && l->texture2 >= 0) {
        float uv[2];
        memcpy(uv, src + l->texture2, sizeof(uv));
        o->u2 = uv[0] * g_us2;
        o->v2 = uv[1] * g_vs2;
    }

    for (i = 0; i < 4; i++) o->diffuse[i] = g_fx[FX_DIFFUSE + i];
    o->specular[0] = o->specular[1] = o->specular[2] = 0.0f;
    if ((flags & FX_LIGHTING) != 0 && g_objspace) {
        float n[3] = { 0.0f, 0.0f, 0.0f }, e[3] = { 0.0f, 0.0f, 0.0f }, inv_n, nn;
        float diffuse[3] = { 0, 0, 0 }, specular[3] = { 0, 0, 0 };
        if (l->normal >= 0) load3(n, src + l->normal);
        if (g_skinned) skin_normal(n);
        nn = DOT3(n[0], n[1], n[2], n[0], n[1], n[2]);
        inv_n = nn > 0.0f ? rsqrt(nn) : 0.0f;
        if (g_any_specular) {
            float ee;
            e[0] = g_eye_obj[0] - p[0]; e[1] = g_eye_obj[1] - p[1]; e[2] = g_eye_obj[2] - p[2];
            ee = DOT3(e[0], e[1], e[2], e[0], e[1], e[2]);
            if (ee > 0.0f) { const float r = rsqrt(ee); e[0] *= r; e[1] *= r; e[2] *= r; }
        }
        /* n against the three lights in one pipelined FIPR sequence */
        const shz_vec3_t nl = shz_vec3_dot3(shz_vec3_init(n[0], n[1], n[2]),
                                            shz_vec3_init(g_light_obj[0][0], g_light_obj[0][1], g_light_obj[0][2]),
                                            shz_vec3_init(g_light_obj[1][0], g_light_obj[1][1], g_light_obj[1][2]),
                                            shz_vec3_init(g_light_obj[2][0], g_light_obj[2][1], g_light_obj[2][2]));
        const float nls[3] = { nl.x, nl.y, nl.z };
        for (int k = 0; k < g_light_count; k++) {
            const int    li = g_lights[k];
            const float *lo = g_light_obj[li];
            const float *ld = g_fx + FX_LIGHT_DIFFUSE + li * 3, *ls = g_fx + FX_LIGHT_SPECULAR + li * 3;
            const float  dotl = -nls[li] * inv_n;
            if (dotl < 0.0f) continue;
            diffuse[0] += dotl * ld[0]; diffuse[1] += dotl * ld[1]; diffuse[2] += dotl * ld[2];
            if (g_light_specular[li]) {
                float h0 = e[0] - lo[0], h1 = e[1] - lo[1], h2 = e[2] - lo[2];
                const float hh = DOT3(h0, h1, h2, h0, h1, h2);
                const float hn = DOT3(h0, h1, h2, n[0], n[1], n[2]);
                /* cos^2 = hn^2 / (hh nn) against the threshold (see g_spec_min2) */
                if (hn > 0.0f && hn * hn > g_spec_min2 * hh * nn) {
                    const float doth = hn * rsqrt(hh) * inv_n;
                    const float sp = spec_pow(doth);
                    specular[0] += sp * ls[0]; specular[1] += sp * ls[1]; specular[2] += sp * ls[2];
                }
            }
        }
        for (i = 0; i < 3; i++) {
            o->diffuse[i] = diffuse[i] * g_fx[FX_DIFFUSE + i] + g_fx[FX_EMISSIVE + i];
            o->specular[i] = specular[i] * g_fx[FX_SPECULAR + i];
        }
    } else if ((flags & FX_LIGHTING) != 0) {
        const float *w = g_fx + FX_WORLD, *it = g_fx + FX_WIT;
        float n[3] = { 0.0f, 0.0f, 0.0f }, wn[3], ws[3], eye[3] = { 0.0f, 0.0f, 0.0f }, diffuse[3] = { 0, 0, 0 }, specular[3] = { 0, 0, 0 };
        if (l->normal >= 0) load3(n, src + l->normal);
        if (g_skinned) skin_normal(n);
        ws[0] = p[0] * w[0] + p[1] * w[4] + p[2] * w[8] + w[12];
        ws[1] = p[0] * w[1] + p[1] * w[5] + p[2] * w[9] + w[13];
        ws[2] = p[0] * w[2] + p[1] * w[6] + p[2] * w[10] + w[14];
        if (g_any_specular) {
            for (i = 0; i < 3; i++) eye[i] = g_fx[FX_EYE + i] - ws[i];
            normalize3(eye);
        }
        wn[0] = n[0] * it[0] + n[1] * it[3] + n[2] * it[6];
        wn[1] = n[0] * it[1] + n[1] * it[4] + n[2] * it[7];
        wn[2] = n[0] * it[2] + n[1] * it[5] + n[2] * it[8];
        normalize3(wn);
        /* only lights with a colour (a disabled light contributes 0 in the shader too) */
        for (int k = 0; k < g_light_count; k++) {
            const int    li = g_lights[k];
            const float *dir = g_fx + FX_LIGHT_DIR + li * 3;
            const float *ld = g_fx + FX_LIGHT_DIFFUSE + li * 3, *ls = g_fx + FX_LIGHT_SPECULAR + li * 3;
            const float  dotl = -dot3(dir, wn);
            if (dotl < 0.0f) continue;   /* step(0, dotL) = 0: neither diffuse nor specular */
            diffuse[0] += dotl * ld[0]; diffuse[1] += dotl * ld[1]; diffuse[2] += dotl * ld[2];
            if (g_light_specular[li]) {
                float h[3] = { eye[0] - dir[0], eye[1] - dir[1], eye[2] - dir[2] };
                const float hh = dot3(h, h), hn = dot3(h, wn);   /* wn is a unit vector */
                if (hn > 0.0f && hn * hn > g_spec_min2 * hh) {
                    const float s = spec_pow(hn * rsqrt(hh));
                    specular[0] += s * ls[0]; specular[1] += s * ls[1]; specular[2] += s * ls[2];
                }
            }
        }
        for (i = 0; i < 3; i++) {
            o->diffuse[i] = diffuse[i] * g_fx[FX_DIFFUSE + i] + g_fx[FX_EMISSIVE + i];
            o->specular[i] = specular[i] * g_fx[FX_SPECULAR + i];
        }
    }
    if ((flags & FX_VERTEX_COLOR) != 0 && l->color >= 0) {
        const uint8_t *c = src + l->color;   /* Color: R, G, B, A in memory (A, B, G, R big-endian) */
        for (i = 0; i < 4; i++) o->diffuse[i] *= (float)c[MGRT_BIG_ENDIAN ? 3 - i : i] / 255.0f;
    }
    o->env[0] = o->env[1] = o->env[2] = o->env[3] = 0.0f;
    if ((flags & FX_ENV) != 0) {
        /* EnvironmentMapEffect's vertex shader: eye vector and normal in world space, the
         * reflection reflect(-eye, n), the amount EnvironmentMapAmount, with fresnel
         * pow(max(1 - |dot(eye, n)|, 0), FresnelFactor) times it */
        const float *w = g_fx + FX_WORLD, *it = g_fx + FX_WIT;
        float n[3] = { 0.0f, 0.0f, 0.0f }, wn[3], ws[3], eye[3], d;
        if (l->normal >= 0) load3(n, src + l->normal);
        ws[0] = p[0] * w[0] + p[1] * w[4] + p[2] * w[8] + w[12];
        ws[1] = p[0] * w[1] + p[1] * w[5] + p[2] * w[9] + w[13];
        ws[2] = p[0] * w[2] + p[1] * w[6] + p[2] * w[10] + w[14];
        for (i = 0; i < 3; i++) eye[i] = g_fx[FX_EYE + i] - ws[i];
        normalize3(eye);
        wn[0] = n[0] * it[0] + n[1] * it[3] + n[2] * it[6];
        wn[1] = n[0] * it[1] + n[1] * it[4] + n[2] * it[7];
        wn[2] = n[0] * it[2] + n[1] * it[5] + n[2] * it[8];
        normalize3(wn);
        d = dot3(eye, wn);
        for (i = 0; i < 3; i++) o->env[i] = 2.0f * d * wn[i] - eye[i];
        o->env[3] = g_fx[FX_ENV_AMOUNT];
        if (g_fx[FX_ENV_FRESNEL] >= 0.0f) {
            float f = 1.0f - (d < 0.0f ? -d : d);
            o->env[3] *= f > 0.0f ? powf(f, g_fx[FX_ENV_FRESNEL]) : 0.0f;
        }
    }
    o->fog = 0.0f;
    if ((flags & FX_FOG) != 0) {
        const float *f = g_fx + FX_FOG_VECTOR;
        float fog = p[0] * f[0] + p[1] * f[1] + p[2] * f[2] + f[3];
        o->fog = fog < 0.0f ? 0.0f : fog > 1.0f ? 1.0f : fog;
    }
}

/* Whether nobody sees the triangle. Orientation in clip space (homogeneous determinant of x, y,
 * w): > 0 counter-clockwise on the screen. */
static bool culled(const PreVertex *a, const PreVertex *b, const PreVertex *c)
{
    if ((a->out & b->out & c->out) != 0) return true;   /* all outside one plane of the view */
    {
    const float det = a->x * (b->y * c->w - c->y * b->w) - a->y * (b->x * c->w - c->x * b->w) +
                      a->w * (b->x * c->y - c->x * b->y);
    if (g_cull == 2) return det > 0.0f;
    if (g_cull == 1) return det < 0.0f;
    }
    return false;
}


/* What every draw sets before it reaches the platform: the frame, the viewport and clip, depth,
 * fog colour, blend and sampler state. */
static void finish_state(MgrtState3D *state)
{
    int vx, vy, vw, vh, i;
    float x0, y0, x1, y1;
    mgrt_core_open_frame();
    mgrt_core_get_viewport(&vx, &vy, &vw, &vh);
    mgrt_core_to_screen((float)vx, (float)vy, &x0, &y0);
    mgrt_core_to_screen((float)(vx + vw), (float)(vy + vh), &x1, &y1);
    state->viewport[0] = x0;
    state->viewport[1] = y0;
    state->viewport[2] = x1 - x0;
    state->viewport[3] = y1 - y0;
    mgrt_core_apply_clip();   /* viewport and scissor of the current target */
    state->depth = g_depth;
    for (i = 0; i < 3; i++) state->fog_color[i] = g_fx[FX_FOG_COLOR + i];
    mgrt_gfx_set_state(g_blend, g_linear, g_wrap);
}

/* A BasicEffect draw the platform may take as it is (mgrt_gfx_draw_3d_direct). */
static bool draw_direct(int32_t primitive, const uint8_t *base, int32_t vertex_count, const Layout *l,
                        const void *indices, uint32_t index_size, int32_t primitive_count, uint32_t plat,
                        float us, float vs, MgrtState3D *state)
{
    const int   flags = (int)g_fx[FX_FLAGS];
    MgrtDraw3D  d;
    int         i;
    if ((flags & FX_DIRECT) == 0 || (flags & (FX_FOG | FX_DUAL | FX_SKINNED | FX_ENV)) != 0) return false;
    if ((flags & FX_LIGHTING) != 0 && (flags & FX_VERTEX_COLOR) != 0 && l->color >= 0) return false;
    if (state->texture2 != MGRT_NONE32 || state->env_map != MGRT_NONE32) return false;
    d.primitive = primitive;
    d.primitive_count = primitive_count;
    d.vertices = base;
    d.vertex_count = vertex_count;
    d.stride = l->stride;
    d.position = l->position;
    d.normal = l->normal;
    d.texture = l->texture;
    d.color = l->color;
    d.indices = indices;
    d.index_size = (int)index_size;
    d.world = g_fx + FX_WORLD;
    d.view = g_fx + FX_VIEW;
    d.projection = g_fx + FX_PROJECTION;
    d.wvp = g_fx + FX_WVP;
    for (i = 0; i < 3; i++) d.eye[i] = g_fx[FX_EYE + i];
    d.lighting = (flags & FX_LIGHTING) != 0 && l->normal >= 0;
    d.vertex_color = (flags & FX_VERTEX_COLOR) != 0 && l->color >= 0;
    if ((flags & FX_LIGHTING) != 0 && l->normal < 0) return false;
    for (i = 0; i < 4; i++) d.diffuse[i] = g_fx[FX_DIFFUSE + i];
    for (i = 0; i < 3; i++) {
        d.emissive[i] = g_fx[FX_EMISSIVE + i];
        d.specular[i] = g_fx[FX_SPECULAR + i];
    }
    d.specular_power = g_fx[FX_SPECULAR_POWER];
    for (i = 0; i < 9; i++) {
        d.light_dir[i / 3][i % 3] = g_fx[FX_LIGHT_DIR + i];
        d.light_diffuse[i / 3][i % 3] = g_fx[FX_LIGHT_DIFFUSE + i];
        d.light_specular[i / 3][i % 3] = g_fx[FX_LIGHT_SPECULAR + i];
    }
    d.texture_handle = plat;
    d.us = us;
    d.vs = vs;
    d.cull = g_cull;
    finish_state(state);
    return mgrt_gfx_draw_3d_direct(&d, state);
}

/* Draws `primitive_count` primitives (XNA PrimitiveType: 0 TriangleList, 1 TriangleStrip,
 * 2 LineList, 3 LineStrip) of `vertices` (layout: stride and offsets of position, colour,
 * texture coordinate, normal, -1 when absent). Without `indices` vertex i of the primitives is
 * vertices[vertex_offset + i]; with indices (short[] or int[]) it is
 * vertices[vertex_offset + indices[index_offset + i]], vertex_count vertices from there. */
int32_t mgrt_3d_draw(int32_t primitive, System_Array *vertices, int32_t vertex_offset, int32_t vertex_count,
                     System_Array *indices, int32_t index_offset, int32_t primitive_count, System_Array *layout)
{
    const bool lines = primitive >= 2, strip = primitive == 1 || primitive == 3;
    const int  n = strip ? primitive_count + (lines ? 1 : 2) : primitive_count * (lines ? 2 : 3);
    Layout     l;
    uint8_t   *base;
    uint32_t   plat = MGRT_NONE32, index_size = 0;
    float      us = 1.0f, vs = 1.0f;
    int        i, out = 0;
    MgrtState3D state;

    uint64_t t0 = g_mgrt_profile ? mgrt_plat_time_us() : 0;
    if (vertices == NULL || layout == NULL || layout->Length < 5 || primitive_count <= 0) return 0;
    state.alpha_mode = (int)g_fx[FX_ALPHA_MODE];
    for (i = 0; i < 4; i++) state.alpha_test[i] = g_fx[FX_ALPHA_TEST + i];
    if (state.alpha_mode != MGRT_ALPHA_TEST_NONE && state.alpha_test[2] >= 0.0f && state.alpha_test[3] >= 0.0f)
        state.alpha_mode = MGRT_ALPHA_TEST_NONE;   /* Always */
    if (state.alpha_mode == MGRT_ALPHA_TEST_LESS && state.alpha_test[2] < 0.0f && state.alpha_test[3] < 0.0f)
        return 0;                                  /* Never: nothing is drawn */
    l.texture2 = l.blend_indices = l.blend_weights = -1;   /* shorter layouts: absent */
    memcpy(&l, il2c_array_item0ptr__(layout), sizeof(int32_t) * (size_t)(layout->Length < 8 ? layout->Length : 8));
    if (indices != NULL) {
        index_size = il2c_sizeof__(indices->elementType__);
        if ((intptr_t)index_offset + n > indices->Length) return -1;
    } else {
        vertex_count = n;
    }
    /* by bytes: model vertex buffers are byte[] */
    if (vertex_offset < 0 || l.stride <= 0 ||
        ((int64_t)vertex_offset + vertex_count) * l.stride > (int64_t)vertices->Length * il2c_sizeof__(vertices->elementType__))
        return -1;
    base = (uint8_t *)il2c_array_item0ptr__(vertices) + (size_t)vertex_offset * (size_t)l.stride;
    if (((int)g_fx[FX_FLAGS] & FX_TEXTURE) != 0 && g_fx_texture >= 0)
        if (!mgrt_texture_for_3d(g_fx_texture, &plat, &us, &vs)) plat = MGRT_NONE32;
    state.env_map = MGRT_NONE32;
    state.env_is_cube = false;
    for (i = 0; i < 3; i++) state.env_specular[i] = g_fx[FX_ENV_SPECULAR + i];
    if (((int)g_fx[FX_FLAGS] & FX_ENV) != 0 && g_fx[FX_ENV_CUBE] >= 0.0f)
        if (!mgrt_cube_for_3d((int32_t)g_fx[FX_ENV_CUBE], &state.env_map, &state.env_is_cube)) state.env_map = MGRT_NONE32;
    state.texture2 = MGRT_NONE32;
    state.linear2 = g_linear2;
    state.wrap2 = g_wrap2;
    g_us2 = g_vs2 = 1.0f;
    if (((int)g_fx[FX_FLAGS] & FX_DUAL) != 0 && g_fx[FX_TEXTURE2] >= 0.0f)
        if (!mgrt_texture_for_3d((int32_t)g_fx[FX_TEXTURE2], &state.texture2, &g_us2, &g_vs2)) state.texture2 = MGRT_NONE32;

    /* the platform transforms and lights it itself when it can */
    if (draw_direct(primitive, base, vertex_count, &l,
                    indices != NULL ? (const uint8_t *)il2c_array_item0ptr__(indices) + (size_t)index_offset * index_size : NULL,
                    index_size, primitive_count, plat, us, vs, &state)) {
        if (g_mgrt_profile) {
            mgrt_profile_count((uint32_t)vertex_count, (uint32_t)primitive_count);
            mgrt_profile_add(MGRT_PROF_SUBMIT, mgrt_plat_time_us() - t0);
        }
        return 0;
    }

    /* lights in effect for this draw */
    g_light_count = 0;
    g_any_specular = false;
    for (i = 0; i < 3; i++) {
        const float *ld = g_fx + FX_LIGHT_DIFFUSE + i * 3, *ls = g_fx + FX_LIGHT_SPECULAR + i * 3;
        const bool spec = (ls[0] != 0.0f || ls[1] != 0.0f || ls[2] != 0.0f) &&
                          (g_fx[FX_SPECULAR] != 0.0f || g_fx[FX_SPECULAR + 1] != 0.0f || g_fx[FX_SPECULAR + 2] != 0.0f);
        g_light_specular[i] = spec;
        if (spec) g_any_specular = true;
        if (spec || ld[0] != 0.0f || ld[1] != 0.0f || ld[2] != 0.0f) g_lights[g_light_count++] = i;
    }
    setup_object_space();
    g_pow_exp = g_fx[FX_SPECULAR_POWER];
    g_pow_int = (g_pow_exp >= 0.0f && g_pow_exp <= 256.0f && (float)(int)g_pow_exp == g_pow_exp) ? (int)g_pow_exp : -1;
    spec_threshold();

    g_flags = (int)g_fx[FX_FLAGS];
    g_aligned = ((uintptr_t)base & 3u) == 0 && (l.stride & 3) == 0 &&
                (l.position < 0 || (l.position & 3) == 0) && (l.normal < 0 || (l.normal & 3) == 0) &&
                (l.texture < 0 || (l.texture & 3) == 0);
    {
        static shz_mat4x4_t wvp;   /* 8-byte aligned (shz_mat4x4_t) */
        memcpy(wvp.elem, g_fx + FX_WVP, sizeof(wvp.elem));
        shz_xmtrx_load_4x4(&wvp);
    }

    /* Each referenced vertex transformed once (indexed primitives share them). */
    if (vertex_count > g_map_cap) {
        free(g_map);
        g_map = (int32_t *)malloc(sizeof(int32_t) * (size_t)vertex_count);
        g_map_cap = g_map != NULL ? vertex_count : 0;
        if (g_map == NULL) return -2;
    }
    memset(g_map, 0xFF, sizeof(int32_t) * (size_t)vertex_count);
    if (n > g_shaded_cap) {
        free(g_shaded);
        free(g_pre);
        free(g_final);
        g_shaded = (MgrtVertex3D *)malloc(sizeof(MgrtVertex3D) * (size_t)n);
        g_pre = (PreVertex *)malloc(sizeof(PreVertex) * (size_t)n);
        g_final = (int32_t *)malloc(sizeof(int32_t) * (size_t)n);
        g_shaded_cap = g_shaded != NULL && g_pre != NULL && g_final != NULL ? n : 0;
        if (g_shaded_cap == 0) return -2;
    }
    {
        const int need = lines ? primitive_count * 2 : primitive_count * 3;
        if (need > g_idx_cap) {
            free(g_idx);
            g_idx = (uint32_t *)malloc(sizeof(uint32_t) * (size_t)need);
            g_idx_cap = g_idx != NULL ? need : 0;
            if (g_idx == NULL) return -2;
        }
    }

    /* the n vertices of the primitives, in order, as indices of transformed vertices (written
     * to g_idx first, then rearranged in place below) */
    {
        uint32_t *seq = g_idx;   /* n <= its size: strips have fewer vertices than their list */
        int       pre = 0, shaded = 0;
#ifdef MGRT_PROFILE_DETAIL   /* x1: transforming, x2: lighting */
        uint64_t  td = mgrt_plat_time_us();
#endif
        for (i = 0; i < n; i++) {
            int32_t v = i;
            if (indices != NULL) {
                const uint8_t *ip = (const uint8_t *)il2c_array_item0ptr__(indices) + (size_t)(index_offset + i) * index_size;
                v = index_size == 2 ? (int32_t)*(const uint16_t *)ip : *(const int32_t *)ip;
                if (v < 0 || v >= vertex_count) return -1;
            }
            if (g_map[v] < 0) {
                transform(base + (size_t)v * (size_t)l.stride, &l, &g_pre[pre]);
                g_map[v] = pre++;
            }
            seq[i] = (uint32_t)g_map[v];
        }

#ifdef MGRT_PROFILE_DETAIL
        mgrt_profile_add(MGRT_PROF_X1, mgrt_plat_time_us() - td);
#endif
        /* expand strips, drop what nobody sees */
        if (lines) {
            if (primitive == 3)
                for (i = primitive_count - 1; i >= 0; i--) {
                    seq[i * 2 + 1] = seq[i + 1];
                    seq[i * 2] = seq[i];
                }
            out = primitive_count * 2;
        } else if (strip) {
            /* expanded from a copy: in place it would overwrite what it still reads */
            uint32_t *tmp = (uint32_t *)malloc(sizeof(uint32_t) * (size_t)n);
            if (tmp == NULL) return -2;
            memcpy(tmp, seq, sizeof(uint32_t) * (size_t)n);
            for (i = 0; i < primitive_count; i++) {
                uint32_t a = tmp[i], b = tmp[i + 1], c = tmp[i + 2];
                if (i & 1) { const uint32_t t = a; a = b; b = t; }   /* odd: reversed winding */
                if (culled(&g_pre[a], &g_pre[b], &g_pre[c])) continue;
                seq[out++] = a; seq[out++] = b; seq[out++] = c;
            }
            free(tmp);
        } else {
            for (i = 0; i < primitive_count; i++) {
                const uint32_t a = seq[i * 3], b = seq[i * 3 + 1], c = seq[i * 3 + 2];
                if (culled(&g_pre[a], &g_pre[b], &g_pre[c])) continue;
                seq[out++] = a; seq[out++] = b; seq[out++] = c;
            }
        }

        /* the vertices still referenced, lit, in the order of their first use */
#ifdef MGRT_PROFILE_DETAIL
        td = mgrt_plat_time_us();
#endif
        memset(g_final, 0xFF, sizeof(int32_t) * (size_t)pre);
        for (i = 0; i < out; i++) {
            const uint32_t c = seq[i];
            if (g_final[c] < 0) {
                shade(&g_pre[c], &l, us, vs, &g_shaded[shaded]);
                g_final[c] = shaded++;
            }
            seq[i] = (uint32_t)g_final[c];
        }
#ifdef MGRT_PROFILE_DETAIL
        mgrt_profile_add(MGRT_PROF_X2, mgrt_plat_time_us() - td);
#endif
        if (g_mgrt_profile) mgrt_profile_count((uint32_t)shaded, (uint32_t)(lines ? out / 2 : out / 3));
        vertex_count = shaded;
    }
    if (out == 0) return 0;

    finish_state(&state);
    if (g_mgrt_profile) {
        const uint64_t t1 = mgrt_plat_time_us();
        mgrt_profile_add(MGRT_PROF_SHADE, t1 - t0);
        mgrt_gfx_draw_3d(lines ? MGRT_PRIM_LINES : MGRT_PRIM_TRIANGLES, plat, g_shaded, vertex_count, g_idx, out, &state);
        mgrt_profile_add(MGRT_PROF_SUBMIT, mgrt_plat_time_us() - t1);
        return 0;
    }
    mgrt_gfx_draw_3d(lines ? MGRT_PRIM_LINES : MGRT_PRIM_TRIANGLES, plat, g_shaded, vertex_count, g_idx, out, &state);
    return 0;
}

/* IndexBuffer.SetData/GetData: elements between arrays of the same element size (short and
 * ushort, int and uint). */
void mgrt_copy_elements(System_Array *from, int32_t from_index, System_Array *to, int32_t to_index, int32_t count)
{
    uint32_t size;
    if (from == NULL || to == NULL || count <= 0) return;
    size = il2c_sizeof__(from->elementType__);
    if (size != il2c_sizeof__(to->elementType__) || from_index < 0 || to_index < 0 ||
        (intptr_t)from_index + count > from->Length || (intptr_t)to_index + count > to->Length) {
        il2c_throw_invalidcastexception__();
    }
    memmove((uint8_t *)il2c_array_item0ptr__(to) + (size_t)to_index * size,
            (uint8_t *)il2c_array_item0ptr__(from) + (size_t)from_index * size, (size_t)count * size);
}

/* Bytes per element of an array (T[] of SetData/GetData). */
int32_t mgrt_element_size(System_Array *array)
{
    return array != NULL ? (int32_t)il2c_sizeof__(array->elementType__) : 0;
}

/* VertexBuffer.SetData/GetData: `count` elements of `size` bytes from `from` (byte offset,
 * stride) to `to` (byte offset, stride). Returns false when either array is too short. */
int32_t mgrt_copy_strided(System_Array *from, int32_t from_byte, int32_t from_stride,
                          System_Array *to, int32_t to_byte, int32_t to_stride, int32_t size, int32_t count)
{
    int64_t from_bytes, to_bytes;
    int32_t i;
    uint8_t *src, *dst;

    if (from == NULL || to == NULL || count < 0 || size < 0 || from_byte < 0 || to_byte < 0) return 0;
    if (count == 0) return 1;
    from_bytes = (int64_t)from->Length * il2c_sizeof__(from->elementType__);
    to_bytes = (int64_t)to->Length * il2c_sizeof__(to->elementType__);
    if ((int64_t)from_byte + (int64_t)(count - 1) * from_stride + size > from_bytes ||
        (int64_t)to_byte + (int64_t)(count - 1) * to_stride + size > to_bytes)
        return 0;
    src = (uint8_t *)il2c_array_item0ptr__(from) + from_byte;
    dst = (uint8_t *)il2c_array_item0ptr__(to) + to_byte;
    if (from_stride == size && to_stride == size) {
        memmove(dst, src, (size_t)size * (size_t)count);
        return 1;
    }
    for (i = 0; i < count; i++) memmove(dst + (size_t)i * to_stride, src + (size_t)i * from_stride, (size_t)size);
    return 1;
}

/* ModelMesh.Draw: whether a bounding sphere (in the space World maps from) can be visible with
 * the effect last applied. The six planes of World * View * Projection (Gribb/Hartmann, XNA's
 * 0..w depth); a mesh entirely outside one is not drawn: same picture, no vertices shaded. */
int32_t mgrt_3d_sphere_visible(float cx, float cy, float cz, float radius)
{
    const float *m = g_fx + FX_WVP;
    /* column j of the row-vector matrix: m[j], m[4 + j], m[8 + j], m[12 + j] */
    float planes[6][4];
    int   i, k;
    for (k = 0; k < 4; k++) {
        const float c0 = m[k * 4], c1 = m[k * 4 + 1], c2 = m[k * 4 + 2], c3 = m[k * 4 + 3];
        planes[0][k] = c3 + c0;   /* x >= -w */
        planes[1][k] = c3 - c0;   /* x <= w */
        planes[2][k] = c3 + c1;   /* y >= -w */
        planes[3][k] = c3 - c1;   /* y <= w */
        planes[4][k] = c2;        /* z >= 0 */
        planes[5][k] = c3 - c2;   /* z <= w */
    }
    for (i = 0; i < 6; i++) {
        const float *pl = planes[i];
        const float len2 = shz_dot6f(pl[0], pl[1], pl[2], pl[0], pl[1], pl[2]);
        if (len2 <= 0.0f) continue;
        /* a 1/4096 margin: an approximation must not drop a visible mesh */
        if ((shz_dot6f(pl[0], pl[1], pl[2], cx, cy, cz) + pl[3]) * shz_inv_sqrtf_fsrra(len2) < -radius * 1.00025f - 1e-4f) return 0;
    }
    return 1;
}
