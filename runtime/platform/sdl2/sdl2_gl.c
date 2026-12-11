/* SDL2 graphics on OpenGL ES 2.0 (and what is a superset of it for this file: OpenGL ES 3.0,
 * WebGL, desktop OpenGL 2.1): two shaders of our own, one for the quads and one for the
 * vertices the core shades, as in the PC layer (runtime/platform/pc/pc_raylib.c), whose
 * packages this layer reads.
 *
 * Rows: OpenGL keeps a target's rows bottom up, so a target's texture coordinates are flipped
 * vertically when it is drawn, and what is read back is turned around. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <SDL.h>
#include <SDL_opengles2.h>

#include "../../core/mgrt_platform.h"
#include "sdl2_gfx.h"

#ifndef GL_DEPTH_COMPONENT24
#define GL_DEPTH_COMPONENT24 0x81A6
#endif
#define GL_TEXTURE_WRAP_R_            0x8072
#define GL_TEXTURE_CUBE_MAP_SEAMLESS_ 0x884F

#define MAX_TEXTURES 256
#define MAX_CUBES    32
#define MAX_QUADS    2048

typedef struct {
    GLuint id;            /* 0: free */
    int    w, h;
    int    sampler;       /* filter and wrap set on the texture, 0: none yet */
    bool   target;
    GLuint fbo, depth;
} Texture;

typedef struct {
    float   x, y, u, v;
    uint8_t rgba[4];
} QuadVertex;

static SDL_Window *g_window;
static bool        g_es, g_es3, g_closed;
static int         g_screen_w, g_screen_h;   /* the window */
static int         g_cur_w, g_cur_h;         /* what is drawn into: the window, or a target */

static Texture g_textures[MAX_TEXTURES];
static GLuint  g_cubes[MAX_CUBES];
static GLuint  g_white;

static int  g_blend = -1, g_blend_set = -1;
static bool g_linear = true, g_wrap;
static int  g_clip[4];

static QuadVertex g_quads[MAX_QUADS * 6];
static int        g_quad_count;        /* vertices */
static GLuint     g_quad_texture;      /* the batch's texture */
static GLuint     g_quad_program, g_quad_vbo, g_3d_program, g_3d_vbo;
static GLint      g_quad_scale;
static GLint      g_loc_textured, g_loc_fog, g_loc_tex, g_loc_alpha_mode, g_loc_alpha_test, g_loc_tex2, g_loc_dual,
                  g_loc_env_map, g_loc_env_mode, g_loc_env_specular;

/* --- shaders --------------------------------------------------------------------------------
 * Written in GLSL ES 1.00, which OpenGL ES 3.0 and WebGL 2 take as well; desktop OpenGL gets
 * the same text as GLSL 1.20. */
static const char *g_quad_vs =
    "attribute vec2 aPos; attribute vec2 aUv; attribute vec4 aColor;\n"
    "uniform vec2 scale;\n"
    "varying vec2 uv; varying vec4 color;\n"
    "void main() {\n"
    "    uv = aUv; color = aColor;\n"
    "    gl_Position = vec4(aPos.x * scale.x - 1.0, 1.0 - aPos.y * scale.y, 0.0, 1.0);\n"
    "}\n";
static const char *g_quad_fs =
    "varying vec2 uv; varying vec4 color;\n"
    "uniform sampler2D tex;\n"
    "void main() { gl_FragColor = texture2D(tex, uv) * color; }\n";

/* The core's clip-space positions (XNA's depth range 0..w becomes OpenGL's -w..w) and
 * BasicEffect's pixel stage: texture * diffuse, the second texture, the environment map, the
 * alpha test, + specular * alpha, fog. */
static const char *g_3d_vs =
    "attribute vec4 aPos; attribute vec2 aUv; attribute vec4 aDiffuse; attribute vec4 aSpecular;\n"
    "attribute vec2 aUv2; attribute vec4 aEnv;\n"
    "varying vec2 uv; varying vec4 diffuse; varying vec4 specular; varying vec2 uv2; varying vec4 env;\n"
    "void main() {\n"
    "    uv = aUv; diffuse = aDiffuse; specular = aSpecular; uv2 = aUv2; env = aEnv;\n"
    "    gl_Position = vec4(aPos.x, aPos.y, 2.0 * aPos.z - aPos.w, aPos.w);\n"
    "}\n";
static const char *g_3d_fs =
    "varying vec2 uv; varying vec4 diffuse; varying vec4 specular; varying vec2 uv2; varying vec4 env;\n"
    "uniform samplerCube envMap; uniform int envMode; uniform vec3 envSpecular;\n"
    "uniform sampler2D tex; uniform int textured; uniform vec3 fogColor;\n"
    "uniform int alphaMode; uniform vec4 alphaTest;\n"
    "uniform sampler2D tex2; uniform int dual;\n"
    "void main() {\n"
    "    vec4 c = diffuse;\n"
    "    if (textured != 0) c *= texture2D(tex, uv);\n"
    "    if (dual != 0) { vec4 o = texture2D(tex2, uv2); c.rgb *= 2.0 * o.rgb; c.a *= o.a; }\n"
    "    if (envMode != 0) { vec4 e = textureCube(envMap, env.xyz) * c.a; c.rgb = mix(c.rgb, e.rgb, env.w); c.rgb += envSpecular * e.a; }\n"
    "    if (alphaMode == 1 && ((c.a < alphaTest.x) ? alphaTest.z : alphaTest.w) < 0.0) discard;\n"
    "    if (alphaMode == 2 && ((abs(c.a - alphaTest.x) < alphaTest.y) ? alphaTest.z : alphaTest.w) < 0.0) discard;\n"
    "    c.rgb += specular.rgb * c.a;\n"
    "    c.rgb = mix(c.rgb, fogColor * c.a, specular.a);\n"
    "    gl_FragColor = c;\n"
    "}\n";

static GLuint compile(GLenum type, const char *text)
{
    const char *parts[2];
    GLuint      shader = glCreateShader(type);
    GLint       ok = 0;
    if (g_es) {
        parts[0] = type == GL_FRAGMENT_SHADER
            ? "#version 100\n#ifdef GL_FRAGMENT_PRECISION_HIGH\nprecision highp float;\n#else\nprecision mediump float;\n#endif\n"
            : "#version 100\n";
    } else {
        parts[0] = "#version 120\n";
    }
    parts[1] = text;
    glShaderSource(shader, 2, parts, NULL);
    glCompileShader(shader);
    glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[512];
        glGetShaderInfoLog(shader, sizeof(log), NULL, log);
        mgrt_plat_log("mgrt: shader: ");
        mgrt_plat_log(log);
        mgrt_plat_log("\n");
        glDeleteShader(shader);
        return 0;
    }
    return shader;
}

static GLuint program(const char *vs, const char *fs, const char *const *attributes)
{
    const GLuint v = compile(GL_VERTEX_SHADER, vs), f = compile(GL_FRAGMENT_SHADER, fs);
    GLuint       p;
    GLint        ok = 0;
    int          i;
    if (v == 0 || f == 0) return 0;
    p = glCreateProgram();
    glAttachShader(p, v);
    glAttachShader(p, f);
    for (i = 0; attributes[i] != NULL; i++) glBindAttribLocation(p, (GLuint)i, attributes[i]);
    glLinkProgram(p);
    glDeleteShader(v);
    glDeleteShader(f);
    glGetProgramiv(p, GL_LINK_STATUS, &ok);
    if (!ok) {
        mgrt_plat_log("mgrt: the shaders do not link\n");
        glDeleteProgram(p);
        return 0;
    }
    return p;
}

/* --- the window ------------------------------------------------------------------------------ */

/* The context: OpenGL ES 3.0 (textures of any size repeat), else ES 2.0, else desktop OpenGL
 * 2.1. MGRT_GL=es3|es2|gl takes one only. */
static const struct { const char *name; int profile, major, minor; } g_contexts[] = {
    { "es3", SDL_GL_CONTEXT_PROFILE_ES, 3, 0 },
    { "es2", SDL_GL_CONTEXT_PROFILE_ES, 2, 0 },
    { "gl",  SDL_GL_CONTEXT_PROFILE_COMPATIBILITY, 2, 1 },
};

bool sdl2_gfx_init(const char *title, int width, int height)
{
    static const char *const quad_attributes[] = { "aPos", "aUv", "aColor", NULL };
    static const char *const attributes_3d[] = { "aPos", "aUv", "aDiffuse", "aSpecular", "aUv2", "aEnv", NULL };
    static const uint8_t     white[4] = { 255, 255, 255, 255 };
    const char   *want = getenv("MGRT_GL");
    SDL_GLContext context = NULL;
    size_t        i;

    g_screen_w = width;
    g_screen_h = height;
    for (i = 0; i < sizeof(g_contexts) / sizeof(g_contexts[0]) && context == NULL; i++) {
        if (want != NULL && strcmp(want, g_contexts[i].name) != 0) continue;
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_PROFILE_MASK, g_contexts[i].profile);
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_MAJOR_VERSION, g_contexts[i].major);
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_MINOR_VERSION, g_contexts[i].minor);
        SDL_GL_SetAttribute(SDL_GL_DOUBLEBUFFER, 1);
        SDL_GL_SetAttribute(SDL_GL_DEPTH_SIZE, 24);
        g_window = SDL_CreateWindow(title, SDL_WINDOWPOS_CENTERED, SDL_WINDOWPOS_CENTERED, width, height, SDL_WINDOW_OPENGL);
        if (g_window == NULL) continue;
        context = SDL_GL_CreateContext(g_window);
        if (context == NULL) {
            SDL_DestroyWindow(g_window);
            g_window = NULL;
            continue;
        }
        g_es = g_contexts[i].profile == SDL_GL_CONTEXT_PROFILE_ES;
        g_es3 = g_es && g_contexts[i].major >= 3;
    }
    if (context == NULL) {
        mgrt_plat_log("mgrt: no OpenGL ES 2.0 or OpenGL 2.1 context: ");
        mgrt_plat_log(SDL_GetError());
        mgrt_plat_log("\n");
        return false;
    }
    SDL_GL_SetSwapInterval(1);
    SDL_GetWindowSize(g_window, &g_screen_w, &g_screen_h);

    g_quad_program = program(g_quad_vs, g_quad_fs, quad_attributes);
    g_3d_program = program(g_3d_vs, g_3d_fs, attributes_3d);
    if (g_quad_program == 0 || g_3d_program == 0) return false;
    g_quad_scale = glGetUniformLocation(g_quad_program, "scale");
    glUseProgram(g_quad_program);
    glUniform1i(glGetUniformLocation(g_quad_program, "tex"), 0);
    g_loc_textured = glGetUniformLocation(g_3d_program, "textured");
    g_loc_fog = glGetUniformLocation(g_3d_program, "fogColor");
    g_loc_tex = glGetUniformLocation(g_3d_program, "tex");
    g_loc_alpha_mode = glGetUniformLocation(g_3d_program, "alphaMode");
    g_loc_alpha_test = glGetUniformLocation(g_3d_program, "alphaTest");
    g_loc_tex2 = glGetUniformLocation(g_3d_program, "tex2");
    g_loc_dual = glGetUniformLocation(g_3d_program, "dual");
    g_loc_env_map = glGetUniformLocation(g_3d_program, "envMap");
    g_loc_env_mode = glGetUniformLocation(g_3d_program, "envMode");
    g_loc_env_specular = glGetUniformLocation(g_3d_program, "envSpecular");
    glUseProgram(g_3d_program);
    /* every sampler on its own unit, also unused ones: a samplerCube and a sampler2D on one
     * unit make GL reject the draw */
    glUniform1i(g_loc_tex, 0);
    glUniform1i(g_loc_tex2, 1);
    glUniform1i(g_loc_env_map, 2);
    glGenBuffers(1, &g_quad_vbo);
    glGenBuffers(1, &g_3d_vbo);

    glGenTextures(1, &g_white);
    glBindTexture(GL_TEXTURE_2D, g_white);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, 1, 1, 0, GL_RGBA, GL_UNSIGNED_BYTE, white);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);

    glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
    glPixelStorei(GL_PACK_ALIGNMENT, 1);
    glDisable(GL_CULL_FACE);   /* mirrored and rotated sprites turn their quads around */
    glDisable(GL_DEPTH_TEST);
    glEnable(GL_BLEND);
    /* MonoGame does not filter across a cube map's edges; OpenGL ES 3.0 always does */
    if (!g_es) glDisable(GL_TEXTURE_CUBE_MAP_SEAMLESS_);
    g_cur_w = g_screen_w;
    g_cur_h = g_screen_h;
    return true;
}

void sdl2_gfx_shutdown(void)
{
    g_closed = true;   /* textures disposed after this have no GL context any more */
    if (g_window != NULL) {
        SDL_GL_DeleteContext(SDL_GL_GetCurrentContext());
        SDL_DestroyWindow(g_window);
        g_window = NULL;
    }
}

SDL_Window *sdl2_gfx_window(void)
{
    return g_window;
}

void sdl2_gfx_resized(void)
{
    SDL_GetWindowSize(g_window, &g_screen_w, &g_screen_h);
}

void mgrt_gfx_screen_size(int *width, int *height)
{
    *width = g_screen_w;
    *height = g_screen_h;
}

/* --- quads ----------------------------------------------------------------------------------- */

static void use_blend(void)
{
    if (g_blend_set == g_blend) return;
    switch (g_blend) {
    case MGRT_BLEND_OPAQUE:           glBlendFunc(GL_ONE, GL_ZERO); break;
    case MGRT_BLEND_ADDITIVE:         glBlendFunc(GL_SRC_ALPHA, GL_ONE); break;
    case MGRT_BLEND_NONPREMULTIPLIED: glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA); break;
    default:                          glBlendFunc(GL_ONE, GL_ONE_MINUS_SRC_ALPHA); break;
    }
    g_blend_set = g_blend;
}

static void flush(void)
{
    if (g_quad_count == 0) return;
    use_blend();
    glUseProgram(g_quad_program);
    glUniform2f(g_quad_scale, 2.0f / (float)g_cur_w, 2.0f / (float)g_cur_h);
    glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, g_quad_texture);
    glBindBuffer(GL_ARRAY_BUFFER, g_quad_vbo);
    glBufferData(GL_ARRAY_BUFFER, (GLsizeiptr)(sizeof(QuadVertex) * (size_t)g_quad_count), g_quads, GL_STREAM_DRAW);
    glEnableVertexAttribArray(0);
    glEnableVertexAttribArray(1);
    glEnableVertexAttribArray(2);
    glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, sizeof(QuadVertex), (const void *)0);
    glVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, sizeof(QuadVertex), (const void *)8);
    glVertexAttribPointer(2, 4, GL_UNSIGNED_BYTE, GL_TRUE, sizeof(QuadVertex), (const void *)16);
    glDrawArrays(GL_TRIANGLES, 0, g_quad_count);
    glDisableVertexAttribArray(1);
    glDisableVertexAttribArray(2);
    g_quad_count = 0;
}

/* The scissor for the clip rectangle (OpenGL counts rows from the bottom). */
static void apply_scissor(void)
{
    const int x0 = g_clip[0], y0 = g_clip[1], x1 = g_clip[2], y1 = g_clip[3];
    if (x0 <= 0 && y0 <= 0 && x1 >= g_cur_w && y1 >= g_cur_h) {
        glDisable(GL_SCISSOR_TEST);
    } else {
        glEnable(GL_SCISSOR_TEST);
        glScissor(x0, g_cur_h - y1, x1 > x0 ? x1 - x0 : 0, y1 > y0 ? y1 - y0 : 0);
    }
}

static void clear(uint32_t rgba, bool opaque)
{
    glClearColor((float)(rgba >> 24) / 255.0f, (float)((rgba >> 16) & 255u) / 255.0f, (float)((rgba >> 8) & 255u) / 255.0f,
                 opaque ? 1.0f : (float)(rgba & 255u) / 255.0f);
    glDepthMask(GL_TRUE);
    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
}

void mgrt_gfx_begin_frame(uint32_t clear_rgba)
{
    glBindFramebuffer(GL_FRAMEBUFFER, 0);
    g_cur_w = g_screen_w;
    g_cur_h = g_screen_h;
    glViewport(0, 0, g_cur_w, g_cur_h);
    glDisable(GL_SCISSOR_TEST);
    clear(clear_rgba, true);
    g_blend = -1;
    g_clip[0] = g_clip[1] = 0;
    g_clip[2] = g_screen_w;
    g_clip[3] = g_screen_h;
}

void mgrt_gfx_end_frame(void)
{
    if (g_cur_w != g_screen_w || g_cur_h != g_screen_h) mgrt_gfx_set_target(MGRT_NONE32);
    flush();
    glDisable(GL_SCISSOR_TEST);
    sdl2_frame_end();
}

void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1)
{
    if (x0 == g_clip[0] && y0 == g_clip[1] && x1 == g_clip[2] && y1 == g_clip[3]) return;
    flush();
    g_clip[0] = x0; g_clip[1] = y0; g_clip[2] = x1; g_clip[3] = y1;
    apply_scissor();
}

void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap)
{
    if (blend != g_blend) {
        flush();
        g_blend = blend;
    }
    g_linear = linear_filter;
    g_wrap = wrap;
}

/* The game's SamplerState on a texture (OpenGL keeps filter and wrap per texture). */
static void sampler_for(Texture *t, bool linear, bool repeat)
{
    const int sampler = (linear ? 2 : 1) * 16 + (repeat ? 2 : 1);
    if (t->sampler == sampler) return;
    flush();
    glBindTexture(GL_TEXTURE_2D, t->id);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, linear ? GL_LINEAR : GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, linear ? GL_LINEAR : GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, repeat ? GL_REPEAT : GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, repeat ? GL_REPEAT : GL_CLAMP_TO_EDGE);
    t->sampler = sampler;
}

void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba)
{
    static const int order[6] = { 0, 1, 2, 0, 2, 3 };
    GLuint           id = g_white;
    bool             flip = false;
    int              i;

    if (texture < MAX_TEXTURES && g_textures[texture].id != 0) {
        Texture *t = &g_textures[texture];
        sampler_for(t, g_linear, g_wrap);
        id = t->id;
        flip = t->target;
    }
    if (id != g_quad_texture || g_quad_count + 6 > MAX_QUADS * 6) {
        flush();
        g_quad_texture = id;
    }
    for (i = 0; i < 6; i++) {
        const int   c = order[i];
        QuadVertex *v = &g_quads[g_quad_count++];
        v->x = xy[c * 2];
        v->y = xy[c * 2 + 1];
        v->u = uv[c * 2];
        v->v = flip ? 1.0f - uv[c * 2 + 1] : uv[c * 2 + 1];
        v->rgba[0] = (uint8_t)(rgba >> 24);
        v->rgba[1] = (uint8_t)(rgba >> 16);
        v->rgba[2] = (uint8_t)(rgba >> 8);
        v->rgba[3] = (uint8_t)rgba;
    }
}

/* --- textures -------------------------------------------------------------------------------- */

static uint32_t free_texture(void)
{
    uint32_t i;
    for (i = 0; i < MAX_TEXTURES && g_textures[i].id != 0; i++) {}
    if (i == MAX_TEXTURES) {
        mgrt_plat_log("mgrt: too many textures\n");
        return MGRT_NONE32;
    }
    memset(&g_textures[i], 0, sizeof(g_textures[i]));
    return i;
}

static void new_texture(Texture *t, int w, int h, const void *pixels)
{
    flush();
    glGenTextures(1, &t->id);
    glBindTexture(GL_TEXTURE_2D, t->id);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, w, h, 0, GL_RGBA, GL_UNSIGNED_BYTE, pixels);
    /* without these a texture that is never drawn as a quad (no sampler yet) has no mip maps
     * and is black */
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    t->w = w;
    t->h = h;
}

uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture)
{
    uint32_t i;
    if (texture->format != MGRT_TEX_RGBA8) return MGRT_NONE32;
    i = free_texture();
    if (i != MGRT_NONE32) new_texture(&g_textures[i], texture->stored_width, texture->stored_height, texture + 1);
    return i;
}

void mgrt_gfx_texture_caps(MgrtTextureCaps *caps)
{
    GLint max = 2048;
    glGetIntegerv(GL_MAX_TEXTURE_SIZE, &max);
    caps->rgba8 = true;
    caps->pow2 = false;
    caps->min_size = 1;
    caps->max_size = (uint16_t)(max > 4096 ? 4096 : max);
    caps->cube_maps = true;
}

bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture)
{
    Texture *t;
    if (handle >= MAX_TEXTURES || g_textures[handle].id == 0 || texture->format != MGRT_TEX_RGBA8) return false;
    t = &g_textures[handle];
    if (t->w != texture->stored_width || t->h != texture->stored_height) return false;
    flush();   /* quads queued with the old pixels */
    glBindTexture(GL_TEXTURE_2D, t->id);
    glTexSubImage2D(GL_TEXTURE_2D, 0, 0, 0, t->w, t->h, GL_RGBA, GL_UNSIGNED_BYTE, texture + 1);
    return true;
}

void mgrt_gfx_texture_unload(uint32_t handle)
{
    Texture *t;
    if (g_closed || handle >= MAX_TEXTURES || g_textures[handle].id == 0) return;
    t = &g_textures[handle];
    flush();
    if (g_quad_texture == t->id) g_quad_texture = 0;
    if (t->target) {
        glDeleteFramebuffers(1, &t->fbo);
        glDeleteRenderbuffers(1, &t->depth);
    }
    glDeleteTextures(1, &t->id);
    memset(t, 0, sizeof(*t));
}

uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba)
{
    uint32_t i;
    int      face;
    for (i = 0; i < MAX_CUBES && g_cubes[i] != 0; i++) {}
    if (i == MAX_CUBES) return MGRT_NONE32;
    flush();
    glGenTextures(1, &g_cubes[i]);
    glBindTexture(GL_TEXTURE_CUBE_MAP, g_cubes[i]);
    for (face = 0; face < 6; face++)
        glTexImage2D(GL_TEXTURE_CUBE_MAP_POSITIVE_X + (GLenum)face, 0, GL_RGBA, size, size, 0, GL_RGBA, GL_UNSIGNED_BYTE,
                     rgba + (size_t)face * (size_t)size * (size_t)size * 4u);
    glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glBindTexture(GL_TEXTURE_CUBE_MAP, 0);
    return i;
}

void mgrt_gfx_cube_unload(uint32_t cube)
{
    if (g_closed || cube >= MAX_CUBES || g_cubes[cube] == 0) return;
    glDeleteTextures(1, &g_cubes[cube]);
    g_cubes[cube] = 0;
}

/* --- render targets --------------------------------------------------------------------------- */

uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h)
{
    const uint32_t i = free_texture();
    Texture       *t;
    GLint          bound = 0;
    bool           ok;
    if (i == MGRT_NONE32) return MGRT_NONE32;
    t = &g_textures[i];
    new_texture(t, width, height, NULL);
    glGetIntegerv(GL_FRAMEBUFFER_BINDING, &bound);
    glGenFramebuffers(1, &t->fbo);
    glGenRenderbuffers(1, &t->depth);
    glBindFramebuffer(GL_FRAMEBUFFER, t->fbo);
    glFramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, t->id, 0);
    glBindRenderbuffer(GL_RENDERBUFFER, t->depth);
    /* OpenGL ES 2.0 itself has 16 bits only */
    glRenderbufferStorage(GL_RENDERBUFFER, g_es && !g_es3 ? GL_DEPTH_COMPONENT16 : GL_DEPTH_COMPONENT24, width, height);
    glFramebufferRenderbuffer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_RENDERBUFFER, t->depth);
    ok = glCheckFramebufferStatus(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
    glBindFramebuffer(GL_FRAMEBUFFER, (GLuint)bound);
    t->target = true;
    if (!ok) {
        mgrt_gfx_texture_unload(i);
        return MGRT_NONE32;
    }
    *stored_w = (uint16_t)width;
    *stored_h = (uint16_t)height;
    return i;
}

void mgrt_gfx_set_target(uint32_t target)
{
    flush();
    glDisable(GL_SCISSOR_TEST);
    if (target < MAX_TEXTURES && g_textures[target].target) {
        glBindFramebuffer(GL_FRAMEBUFFER, g_textures[target].fbo);
        g_cur_w = g_textures[target].w;
        g_cur_h = g_textures[target].h;
    } else {
        glBindFramebuffer(GL_FRAMEBUFFER, 0);
        g_cur_w = g_screen_w;
        g_cur_h = g_screen_h;
    }
    glViewport(0, 0, g_cur_w, g_cur_h);
    g_clip[0] = g_clip[1] = 0;
    g_clip[2] = g_cur_w;
    g_clip[3] = g_cur_h;
}

void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1)
{
    const int keep[4] = { g_clip[0], g_clip[1], g_clip[2], g_clip[3] };
    flush();
    g_clip[0] = x0; g_clip[1] = y0; g_clip[2] = x1; g_clip[3] = y1;
    apply_scissor();
    clear(rgba, false);
    g_clip[0] = keep[0]; g_clip[1] = keep[1]; g_clip[2] = keep[2]; g_clip[3] = keep[3];
    apply_scissor();
}

/* glReadPixels gives the bottom row first. */
static void flip_rows(uint8_t *rgba, int width, int height)
{
    const size_t row = (size_t)width * 4u;
    uint8_t     *tmp = (uint8_t *)malloc(row);
    int          y;
    if (tmp == NULL) return;
    for (y = 0; y < height / 2; y++) {
        uint8_t *a = rgba + (size_t)y * row, *b = rgba + (size_t)(height - 1 - y) * row;
        memcpy(tmp, a, row);
        memcpy(a, b, row);
        memcpy(b, tmp, row);
    }
    free(tmp);
}

bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height)
{
    Texture *t;
    GLint    bound = 0;
    if (target >= MAX_TEXTURES || !g_textures[target].target) return false;
    t = &g_textures[target];
    if (t->w < width || t->h < height) return false;
    flush();
    glGetIntegerv(GL_FRAMEBUFFER_BINDING, &bound);
    glBindFramebuffer(GL_FRAMEBUFFER, t->fbo);
    /* the content's top row is the texture's last */
    glReadPixels(0, t->h - height, width, height, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
    glBindFramebuffer(GL_FRAMEBUFFER, (GLuint)bound);
    flip_rows(rgba, width, height);
    return true;
}

uint8_t *sdl2_gfx_read_screen(int *width, int *height)
{
    uint8_t *rgba = (uint8_t *)malloc((size_t)g_screen_w * (size_t)g_screen_h * 4u);
    int      i;
    if (rgba == NULL) return NULL;
    flush();
    glReadPixels(0, 0, g_screen_w, g_screen_h, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
    flip_rows(rgba, g_screen_w, g_screen_h);
    for (i = 0; i < g_screen_w * g_screen_h; i++) rgba[i * 4 + 3] = 255;
    *width = g_screen_w;
    *height = g_screen_h;
    return rgba;
}

/* The profile (MGRT_PROFILE) goes to the log only: this layer has no font. */
void mgrt_gfx_overlay(const char *text)
{
    (void)text;
}

/* --- 3D -------------------------------------------------------------------------------------- */

/* The core shades every vertex here. */
bool mgrt_gfx_draw_3d_direct(const MgrtDraw3D *draw, const MgrtState3D *state)
{
    (void)draw; (void)state;
    return false;
}

void mgrt_gfx_draw_3d(int primitive, uint32_t texture, const MgrtVertex3D *shaded, int vertex_count,
                      const uint32_t *indices, int count, const MgrtState3D *state)
{
    static MgrtVertex3D *v;
    static int           v_cap;
    Texture *t1 = texture < MAX_TEXTURES && g_textures[texture].id != 0 ? &g_textures[texture] : NULL;
    Texture *t2 = state->texture2 < MAX_TEXTURES && g_textures[state->texture2].id != 0 ? &g_textures[state->texture2] : NULL;
    const bool env = state->env_map != MGRT_NONE32 && state->env_is_cube && state->env_map < MAX_CUBES && g_cubes[state->env_map] != 0;
    int      i;

    (void)vertex_count;
    if (count <= 0) return;
    /* expanded into a list (GL_TRIANGLES / GL_LINES) */
    if (count > v_cap) {
        free(v);
        v = (MgrtVertex3D *)malloc(sizeof(MgrtVertex3D) * (size_t)count);
        v_cap = v != NULL ? count : 0;
        if (v == NULL) return;
    }
    for (i = 0; i < count; i++) v[i] = shaded[indices[i]];
    if (t1 != NULL && t1->target)   /* a render target: rows bottom up */
        for (i = 0; i < count; i++) v[i].v = 1.0f - v[i].v;
    if (t2 != NULL && t2->target)
        for (i = 0; i < count; i++) v[i].v2 = 1.0f - v[i].v2;
    flush();   /* quads before this draw */
    use_blend();
    if (t1 != NULL) sampler_for(t1, g_linear, g_wrap);
    if (t2 != NULL) sampler_for(t2, state->linear2, state->wrap2);
    glViewport((int)state->viewport[0], g_cur_h - (int)(state->viewport[1] + state->viewport[3]),
               (int)state->viewport[2], (int)state->viewport[3]);
    if (state->depth != MGRT_DEPTH_NONE) {
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
        glDepthMask(state->depth == MGRT_DEPTH_WRITE ? GL_TRUE : GL_FALSE);
    }
    glUseProgram(g_3d_program);
    glUniform1i(g_loc_textured, t1 != NULL);
    glUniform3fv(g_loc_fog, 1, state->fog_color);
    glUniform1i(g_loc_alpha_mode, state->alpha_mode);
    glUniform4fv(g_loc_alpha_test, 1, state->alpha_test);
    glUniform1i(g_loc_dual, t2 != NULL);
    glUniform1i(g_loc_env_mode, env);
    glUniform3fv(g_loc_env_specular, 1, state->env_specular);
    if (env) {
        const GLint filter = state->linear2 ? GL_LINEAR : GL_NEAREST, wrap = state->wrap2 ? GL_REPEAT : GL_CLAMP_TO_EDGE;
        glActiveTexture(GL_TEXTURE2);
        glBindTexture(GL_TEXTURE_CUBE_MAP, g_cubes[state->env_map]);
        /* SamplerStates[1], as MonoGame's EnvironmentMapEffect samples it */
        glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_MIN_FILTER, filter);
        glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_MAG_FILTER, filter);
        glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_WRAP_S, wrap);
        glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_WRAP_T, wrap);
        if (!g_es || g_es3) glTexParameteri(GL_TEXTURE_CUBE_MAP, GL_TEXTURE_WRAP_R_, wrap);
    }
    if (t2 != NULL) {
        glActiveTexture(GL_TEXTURE1);
        glBindTexture(GL_TEXTURE_2D, t2->id);
    }
    glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, t1 != NULL ? t1->id : g_white);
    glBindBuffer(GL_ARRAY_BUFFER, g_3d_vbo);
    glBufferData(GL_ARRAY_BUFFER, (GLsizeiptr)(sizeof(MgrtVertex3D) * (size_t)count), v, GL_STREAM_DRAW);
    {
        static const struct { int size; size_t offset; } a[6] = {
            { 4, offsetof(MgrtVertex3D, x) }, { 2, offsetof(MgrtVertex3D, u) }, { 4, offsetof(MgrtVertex3D, diffuse) },
            { 4, offsetof(MgrtVertex3D, specular) }, { 2, offsetof(MgrtVertex3D, u2) }, { 4, offsetof(MgrtVertex3D, env) },
        };
        for (i = 0; i < 6; i++) {
            glEnableVertexAttribArray((GLuint)i);
            glVertexAttribPointer((GLuint)i, a[i].size, GL_FLOAT, GL_FALSE, sizeof(MgrtVertex3D), (const void *)a[i].offset);
        }
    }
    glDrawArrays(primitive == MGRT_PRIM_LINES ? GL_LINES : GL_TRIANGLES, 0, count);
    for (i = 1; i < 6; i++) glDisableVertexAttribArray((GLuint)i);
    if (env) {
        glActiveTexture(GL_TEXTURE2);
        glBindTexture(GL_TEXTURE_CUBE_MAP, 0);
        glActiveTexture(GL_TEXTURE0);
    }
    if (state->depth != MGRT_DEPTH_NONE) {
        glDepthMask(GL_TRUE);   /* the clear at the next frame writes depth */
        glDisable(GL_DEPTH_TEST);
    }
    glViewport(0, 0, g_cur_w, g_cur_h);
}
