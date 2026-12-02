/* PC platform layer on top of raylib (adapted from the Godot Retro Runtime's pc_raylib.c).
 * Development and test target: a window of MGRT_SCREEN_WIDTH x MGRT_SCREEN_HEIGHT, the first
 * gamepad raylib finds, the keyboard. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include <raylib.h>
#include <rlgl.h>

#include "../../core/mgrt_platform.h"

uint8_t mgrt_plat_id(void)
{
    return MGRT_PLATFORM_PC;
}

void mgrt_plat_boot(void)
{
}

static int g_screen_w = MGRT_SCREEN_WIDTH, g_screen_h = MGRT_SCREEN_HEIGHT;

/* pc_audio.c */
void pc_audio_init(void);
void pc_audio_shutdown(void);

/* The window has the size of the game's back buffer, as with MonoGame on the PC. A back
 * buffer that does not fit on the monitor (1920x1080 games) gets a smaller window and the
 * scaling layer shrinks the frame, except in the test mode (MGRT_FRAMES), whose screenshots
 * must have the back buffer's size. MGRT_WINDOW=WxH sets the window size. */
/* The window for a back buffer of width x height (see mgrt_plat_init). */
static void fit_window(int width, int height, bool initial)
{
    const char *window = getenv("MGRT_WINDOW");

    if (width > 0 && height > 0) {
        g_screen_w = width;
        g_screen_h = height;
    }
    if (window != NULL) {
        int w = 0, h = 0;
        if (sscanf(window, "%dx%d", &w, &h) == 2 && w > 0 && h > 0) {
            g_screen_w = w;
            g_screen_h = h;
            SetWindowSize(w, h);
        }
        return;
    }
    if (!initial) SetWindowSize(g_screen_w, g_screen_h);
    if (getenv("MGRT_FRAMES") == NULL) {
        const int monitor = GetCurrentMonitor();
        const int mw = GetMonitorWidth(monitor) * 9 / 10, mh = GetMonitorHeight(monitor) * 9 / 10;
        if (mw > 0 && mh > 0 && (g_screen_w > mw || g_screen_h > mh)) {
            const float s = (float)mw / g_screen_w < (float)mh / g_screen_h ? (float)mw / g_screen_w : (float)mh / g_screen_h;
            g_screen_w = (int)(g_screen_w * s);
            g_screen_h = (int)(g_screen_h * s);
            SetWindowSize(g_screen_w, g_screen_h);
            SetWindowPosition((GetMonitorWidth(monitor) - g_screen_w) / 2, (GetMonitorHeight(monitor) - g_screen_h) / 2);
        }
    }
}

bool mgrt_plat_init(const char *title, int width, int height)
{
    SetTraceLogLevel(LOG_WARNING);
    if (width > 0 && height > 0) {
        g_screen_w = width;
        g_screen_h = height;
    }
    InitWindow(g_screen_w, g_screen_h, title);
    if (!IsWindowReady()) {
        fprintf(stderr, "mgrt: cannot open a window\n");
        return false;
    }
    fit_window(width, height, true);
    SetExitKey(KEY_NULL); /* Escape belongs to the game */
    pc_audio_init();
    SetTargetFPS(60);
    return true;
}

static bool g_closed;

void mgrt_plat_resize(int width, int height)
{
    fit_window(width, height, false);
}

void mgrt_plat_shutdown(void)
{
    pc_audio_shutdown();
    CloseWindow();
    g_closed = true;   /* textures disposed after this have no GL context any more */
}

bool mgrt_plat_should_quit(void)
{
    return WindowShouldClose();
}

uint64_t mgrt_plat_time_us(void)
{
    return (uint64_t)(GetTime() * 1000000.0);
}

void mgrt_plat_log(const char *text)
{
    /* Console.WriteLine (IL2C) writes wide characters, which makes stdout wide-oriented:
     * from then on glibc drops narrow output silently */
    if (fwide(stdout, 0) > 0) fwprintf(stdout, L"%s", text);
    else fputs(text, stdout);
    fflush(stdout);
}

bool mgrt_plat_screenshot(const char *path)
{
    Image image;
    bool  ok;

    rlDrawRenderBatchActive();
    image = LoadImageFromScreen();
    ok = ExportImage(image, path);
    UnloadImage(image);
    return ok;
}

/* --- input --------------------------------------------------------------------------- */

/* XNA Buttons bits (MonoGame 3.5 values). */
enum {
    XB_DPAD_UP = 1, XB_DPAD_DOWN = 2, XB_DPAD_LEFT = 4, XB_DPAD_RIGHT = 8,
    XB_START = 16, XB_BACK = 32, XB_LEFT_STICK = 64, XB_RIGHT_STICK = 128,
    XB_LEFT_SHOULDER = 256, XB_RIGHT_SHOULDER = 512, XB_BIG_BUTTON = 2048,
    XB_A = 4096, XB_B = 8192, XB_X = 16384, XB_Y = 32768,
};

static const struct { int raylib; uint32_t xna; } g_pad_buttons[] = {
    { GAMEPAD_BUTTON_LEFT_FACE_UP,     XB_DPAD_UP },
    { GAMEPAD_BUTTON_LEFT_FACE_DOWN,   XB_DPAD_DOWN },
    { GAMEPAD_BUTTON_LEFT_FACE_LEFT,   XB_DPAD_LEFT },
    { GAMEPAD_BUTTON_LEFT_FACE_RIGHT,  XB_DPAD_RIGHT },
    { GAMEPAD_BUTTON_MIDDLE_RIGHT,     XB_START },
    { GAMEPAD_BUTTON_MIDDLE_LEFT,      XB_BACK },
    { GAMEPAD_BUTTON_MIDDLE,           XB_BIG_BUTTON },
    { GAMEPAD_BUTTON_LEFT_THUMB,       XB_LEFT_STICK },
    { GAMEPAD_BUTTON_RIGHT_THUMB,      XB_RIGHT_STICK },
    { GAMEPAD_BUTTON_LEFT_TRIGGER_1,   XB_LEFT_SHOULDER },
    { GAMEPAD_BUTTON_RIGHT_TRIGGER_1,  XB_RIGHT_SHOULDER },
    { GAMEPAD_BUTTON_RIGHT_FACE_DOWN,  XB_A },
    { GAMEPAD_BUTTON_RIGHT_FACE_RIGHT, XB_B },
    { GAMEPAD_BUTTON_RIGHT_FACE_LEFT,  XB_X },
    { GAMEPAD_BUTTON_RIGHT_FACE_UP,    XB_Y },
};

void mgrt_plat_pad_state(int index, MgrtPadState *out)
{
    size_t i;

    if (!IsGamepadAvailable(index)) {
        return;
    }
    out->connected = true;
    /* raylib maps every pad to the Xbox layout */
    out->has = MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y | MGRT_HAS_RIGHT_X | MGRT_HAS_RIGHT_Y |
               MGRT_HAS_LEFT_TRIGGER | MGRT_HAS_RIGHT_TRIGGER;
    for (i = 0; i < sizeof(g_pad_buttons) / sizeof(g_pad_buttons[0]); i++) {
        out->has |= g_pad_buttons[i].xna;
        if (IsGamepadButtonDown(index, g_pad_buttons[i].raylib)) {
            out->buttons |= g_pad_buttons[i].xna;
        }
    }
    out->left_x = GetGamepadAxisMovement(index, GAMEPAD_AXIS_LEFT_X);
    out->left_y = -GetGamepadAxisMovement(index, GAMEPAD_AXIS_LEFT_Y);   /* XNA: up is positive */
    out->right_x = GetGamepadAxisMovement(index, GAMEPAD_AXIS_RIGHT_X);
    out->right_y = -GetGamepadAxisMovement(index, GAMEPAD_AXIS_RIGHT_Y);
    /* raylib reports triggers as -1..1 */
    out->left_trigger = (GetGamepadAxisMovement(index, GAMEPAD_AXIS_LEFT_TRIGGER) + 1.0f) * 0.5f;
    out->right_trigger = (GetGamepadAxisMovement(index, GAMEPAD_AXIS_RIGHT_TRIGGER) + 1.0f) * 0.5f;
}

/* raylib's desktop (GLFW) back-end has no rumble ("SetGamepadVibration() not available"). */
bool mgrt_plat_pad_vibrate(int index, float left, float right)
{
    (void)index; (void)left; (void)right;
    return false;
}

/* The mouse, in window pixels. The wheel is summed in mgrt_plat_input_frame (raylib reports
 * the movement of the last frame). */
static int32_t g_wheel, g_hwheel;

void mgrt_plat_mouse_state(MgrtMouseState *out)
{
    const Vector2 p = GetMousePosition();
    out->present = true;
    out->x = p.x;
    out->y = p.y;
    out->buttons = (IsMouseButtonDown(MOUSE_BUTTON_LEFT) ? 1u : 0u) |
                   (IsMouseButtonDown(MOUSE_BUTTON_RIGHT) ? 2u : 0u) |
                   (IsMouseButtonDown(MOUSE_BUTTON_MIDDLE) ? 4u : 0u) |
                   (IsMouseButtonDown(MOUSE_BUTTON_SIDE) ? 8u : 0u) |
                   (IsMouseButtonDown(MOUSE_BUTTON_EXTRA) ? 16u : 0u);
    out->wheel = g_wheel;
    out->hwheel = g_hwheel;
}

void mgrt_plat_mouse_set(float x, float y)
{
    SetMousePosition((int)x, (int)y);
}

void mgrt_plat_mouse_visible(bool visible)
{
    if (visible) ShowCursor();
    else HideCursor();
}

void mgrt_plat_input_frame(void)
{
    const Vector2 move = GetMouseWheelMoveV();
    g_wheel += (int32_t)(move.y * 120.0f);
    g_hwheel += (int32_t)(move.x * 120.0f);
}

/* XNA Keys (Windows virtual key codes) to raylib keys. Letters, digits and space have the
 * same codes in both; the rest is in this table. */
static const struct { uint8_t xna; int raylib; } g_keys[] = {
    { 8, KEY_BACKSPACE }, { 9, KEY_TAB }, { 13, KEY_ENTER }, { 19, KEY_PAUSE }, { 20, KEY_CAPS_LOCK },
    { 27, KEY_ESCAPE }, { 33, KEY_PAGE_UP }, { 34, KEY_PAGE_DOWN }, { 35, KEY_END }, { 36, KEY_HOME },
    { 37, KEY_LEFT }, { 38, KEY_UP }, { 39, KEY_RIGHT }, { 40, KEY_DOWN }, { 44, KEY_PRINT_SCREEN },
    { 45, KEY_INSERT }, { 46, KEY_DELETE },
    { 96, KEY_KP_0 }, { 97, KEY_KP_1 }, { 98, KEY_KP_2 }, { 99, KEY_KP_3 }, { 100, KEY_KP_4 },
    { 101, KEY_KP_5 }, { 102, KEY_KP_6 }, { 103, KEY_KP_7 }, { 104, KEY_KP_8 }, { 105, KEY_KP_9 },
    { 106, KEY_KP_MULTIPLY }, { 107, KEY_KP_ADD }, { 109, KEY_KP_SUBTRACT }, { 110, KEY_KP_DECIMAL },
    { 111, KEY_KP_DIVIDE },
    { 112, KEY_F1 }, { 113, KEY_F2 }, { 114, KEY_F3 }, { 115, KEY_F4 }, { 116, KEY_F5 }, { 117, KEY_F6 },
    { 118, KEY_F7 }, { 119, KEY_F8 }, { 120, KEY_F9 }, { 121, KEY_F10 }, { 122, KEY_F11 }, { 123, KEY_F12 },
    { 144, KEY_NUM_LOCK }, { 145, KEY_SCROLL_LOCK },
    { 160, KEY_LEFT_SHIFT }, { 161, KEY_RIGHT_SHIFT }, { 162, KEY_LEFT_CONTROL }, { 163, KEY_RIGHT_CONTROL },
    { 164, KEY_LEFT_ALT }, { 165, KEY_RIGHT_ALT }, { 91, KEY_LEFT_SUPER }, { 92, KEY_RIGHT_SUPER },
    { 186, KEY_SEMICOLON }, { 187, KEY_EQUAL }, { 188, KEY_COMMA }, { 189, KEY_MINUS }, { 190, KEY_PERIOD },
    { 191, KEY_SLASH }, { 192, KEY_GRAVE }, { 219, KEY_LEFT_BRACKET }, { 220, KEY_BACKSLASH },
    { 221, KEY_RIGHT_BRACKET }, { 222, KEY_APOSTROPHE },
};

bool mgrt_plat_key_down(int xna_key)
{
    size_t i;

    if ((xna_key >= 'A' && xna_key <= 'Z') || (xna_key >= '0' && xna_key <= '9') || xna_key == ' ') {
        return IsKeyDown(xna_key);
    }
    for (i = 0; i < sizeof(g_keys) / sizeof(g_keys[0]); i++) {
        if (g_keys[i].xna == xna_key) {
            return IsKeyDown(g_keys[i].raylib);
        }
    }
    return false;
}

/* --- graphics ------------------------------------------------------------------------ */

#define MAX_TEXTURES 256

static Texture2D g_textures[MAX_TEXTURES];
static int       g_tex_sampler[MAX_TEXTURES]; /* sampler state set on the texture, 0 = none yet */
static int       g_blend = -1;
static bool      g_linear = true, g_wrap;
static int       g_clip[4];
static bool      g_clipping;
/* Render targets: g_textures[i] is the colour texture of g_rt[i]. What is drawn into is
 * g_cur_w x g_cur_h (the window, or the target in use). OpenGL keeps the target's rows bottom
 * up, so texture coordinates of a target are flipped vertically when it is drawn. */
static RenderTexture2D g_rt[MAX_TEXTURES];
static bool            g_is_rt[MAX_TEXTURES];
static bool            g_in_target;
static int             g_cur_w, g_cur_h;

/* The scissor for the clip rectangle (OpenGL counts rows from the bottom). */
static void apply_scissor(void)
{
    const int x0 = g_clip[0], y0 = g_clip[1], x1 = g_clip[2], y1 = g_clip[3];
    if (x0 <= 0 && y0 <= 0 && x1 >= g_cur_w && y1 >= g_cur_h) {
        rlDisableScissorTest();
        g_clipping = false;
    } else {
        rlEnableScissorTest();
        rlScissor(x0, g_cur_h - y1, x1 > x0 ? x1 - x0 : 0, y1 > y0 ? y1 - y0 : 0);
        g_clipping = true;
    }
}

void mgrt_gfx_screen_size(int *width, int *height)
{
    *width = g_screen_w;
    *height = g_screen_h;
}

void mgrt_gfx_begin_frame(uint32_t clear_rgba)
{
    BeginDrawing();
    ClearBackground((Color){ (unsigned char)(clear_rgba >> 24), (unsigned char)(clear_rgba >> 16),
                             (unsigned char)(clear_rgba >> 8), 255 });
    rlDisableBackfaceCulling(); /* mirrored and rotated sprites turn their quads around */
    g_blend = -1;
    g_cur_w = g_screen_w;
    g_cur_h = g_screen_h;
    g_in_target = false;
    g_clip[0] = g_clip[1] = 0;
    g_clip[2] = g_screen_w;
    g_clip[3] = g_screen_h;
    g_clipping = false;
}

void mgrt_gfx_set_clip(int x0, int y0, int x1, int y1)
{
    if (x0 == g_clip[0] && y0 == g_clip[1] && x1 == g_clip[2] && y1 == g_clip[3]) return;
    g_clip[0] = x0; g_clip[1] = y0; g_clip[2] = x1; g_clip[3] = y1;
    rlDrawRenderBatchActive();
    apply_scissor();
}

uint32_t mgrt_gfx_target_create(int width, int height, uint16_t *stored_w, uint16_t *stored_h)
{
    uint32_t i;
    for (i = 0; i < MAX_TEXTURES; i++) {
        if (g_textures[i].id == 0) {
            RenderTexture2D rt = LoadRenderTexture(width, height);
            if (rt.id == 0) return MGRT_NONE32;
            g_rt[i] = rt;
            g_is_rt[i] = true;
            g_textures[i] = rt.texture;
            g_tex_sampler[i] = 0;
            *stored_w = (uint16_t)width;
            *stored_h = (uint16_t)height;
            return i;
        }
    }
    return MGRT_NONE32;
}

void mgrt_gfx_set_target(uint32_t target)
{
    rlDrawRenderBatchActive();
    rlDisableScissorTest();
    if (g_in_target) EndTextureMode();
    g_in_target = false;
    g_cur_w = g_screen_w;
    g_cur_h = g_screen_h;
    if (target < MAX_TEXTURES && g_is_rt[target]) {
        BeginTextureMode(g_rt[target]);
        g_in_target = true;
        g_cur_w = g_rt[target].texture.width;
        g_cur_h = g_rt[target].texture.height;
    }
    rlDisableBackfaceCulling();
    g_clip[0] = g_clip[1] = 0;
    g_clip[2] = g_cur_w;
    g_clip[3] = g_cur_h;
    g_clipping = false;
}

void mgrt_gfx_clear(uint32_t rgba, int x0, int y0, int x1, int y1)
{
    const int keep[4] = { g_clip[0], g_clip[1], g_clip[2], g_clip[3] };
    rlDrawRenderBatchActive();
    g_clip[0] = x0; g_clip[1] = y0; g_clip[2] = x1; g_clip[3] = y1;
    apply_scissor();
    ClearBackground((Color){ (unsigned char)(rgba >> 24), (unsigned char)(rgba >> 16),
                             (unsigned char)(rgba >> 8), (unsigned char)rgba });
    g_clip[0] = keep[0]; g_clip[1] = keep[1]; g_clip[2] = keep[2]; g_clip[3] = keep[3];
    apply_scissor();
}

bool mgrt_gfx_target_read(uint32_t target, uint8_t *rgba, int width, int height)
{
    Image image;
    int   row;
    if (target >= MAX_TEXTURES || !g_is_rt[target]) return false;
    rlDrawRenderBatchActive();
    image = LoadImageFromTexture(g_textures[target]);
    if (image.data == NULL || image.width < width || image.height < height) {
        UnloadImage(image);
        return false;
    }
    ImageFormat(&image, PIXELFORMAT_UNCOMPRESSED_R8G8B8A8);
    for (row = 0; row < height; row++)   /* OpenGL's rows are bottom up */
        memcpy(rgba + (size_t)row * (size_t)width * 4u,
               (const uint8_t *)image.data + (size_t)(image.height - 1 - row) * (size_t)image.width * 4u, (size_t)width * 4u);
    UnloadImage(image);
    return true;
}

static char g_overlay[200];

void mgrt_gfx_overlay(const char *text)
{
    snprintf(g_overlay, sizeof(g_overlay), "%s", text != NULL ? text : "");
}

void mgrt_gfx_end_frame(void)
{
    if (g_in_target) mgrt_gfx_set_target(MGRT_NONE32);
    if (g_overlay[0] != 0) {
        rlDisableScissorTest();
        g_clipping = false;
        DrawRectangle(0, 0, MeasureText(g_overlay, 20) + 8, 24, (Color){ 0, 0, 0, 200 });
        DrawText(g_overlay, 4, 2, 20, (Color){ 255, 255, 0, 255 });
    }
    rlDrawRenderBatchActive();
    rlDisableScissorTest();
    g_clipping = false;
    if (g_blend >= 0) EndBlendMode();
    EndDrawing();
}

uint32_t mgrt_gfx_texture_load(const MgrtTextureAsset *texture)
{
    Image    image;
    uint32_t i;

    if (texture->format != MGRT_TEX_RGBA8) return MGRT_NONE32;
    image = (Image){ (void *)(texture + 1), texture->stored_width, texture->stored_height, 1,
                     PIXELFORMAT_UNCOMPRESSED_R8G8B8A8 };
    for (i = 0; i < MAX_TEXTURES; i++) {
        if (g_textures[i].id == 0) {
            g_textures[i] = LoadTextureFromImage(image);
            g_tex_sampler[i] = 0;
            return i;
        }
    }
    TraceLog(LOG_WARNING, "mgrt: more than %d textures", MAX_TEXTURES);
    return MGRT_NONE32;
}

void mgrt_gfx_texture_caps(MgrtTextureCaps *caps)
{
    caps->rgba8 = true;
    caps->pow2 = false;
    caps->min_size = 1;
    caps->max_size = 4096;
    caps->cube_maps = true;
}

bool mgrt_gfx_texture_update(uint32_t handle, const MgrtTextureAsset *texture)
{
    if (handle >= MAX_TEXTURES || g_textures[handle].id == 0 || texture->format != MGRT_TEX_RGBA8 ||
        g_textures[handle].width != texture->stored_width || g_textures[handle].height != texture->stored_height)
        return false;
    rlDrawRenderBatchActive();   /* quads queued with the old pixels */
    UpdateTexture(g_textures[handle], texture + 1);
    return true;
}

void mgrt_gfx_texture_unload(uint32_t handle)
{
    if (!g_closed && handle < MAX_TEXTURES && g_textures[handle].id != 0) {
        if (g_is_rt[handle]) UnloadRenderTexture(g_rt[handle]);
        else UnloadTexture(g_textures[handle]);
        g_textures[handle].id = 0;
        g_is_rt[handle] = false;
    }
}

void mgrt_gfx_set_state(int blend, bool linear_filter, bool wrap)
{
    if (blend != g_blend) {
        rlDrawRenderBatchActive();
        if (g_blend >= 0) EndBlendMode();
        switch (blend) {
        case MGRT_BLEND_OPAQUE:   rlSetBlendFactors(RL_ONE, RL_ZERO, RL_FUNC_ADD); break;
        case MGRT_BLEND_ADDITIVE: rlSetBlendFactors(RL_SRC_ALPHA, RL_ONE, RL_FUNC_ADD); break;
        case MGRT_BLEND_NONPREMULTIPLIED: rlSetBlendFactors(RL_SRC_ALPHA, RL_ONE_MINUS_SRC_ALPHA, RL_FUNC_ADD); break;
        default:                rlSetBlendFactors(RL_ONE, RL_ONE_MINUS_SRC_ALPHA, RL_FUNC_ADD); break;
        }
        BeginBlendMode(BLEND_CUSTOM);
        g_blend = blend;
    }
    g_linear = linear_filter;
    g_wrap = wrap;
}

void mgrt_gfx_draw_quad(uint32_t texture, const float *xy, const float *uv, uint32_t rgba)
{
    /* rlgl wants quads counter-clockwise on screen: top left, bottom left, bottom right,
     * top right. */
    static const int order[4] = { 0, 3, 2, 1 };
    unsigned int     id = rlGetTextureIdDefault();
    int              i;
    const bool       flip = texture < MAX_TEXTURES && g_is_rt[texture];   /* rows bottom up */

    if (texture < MAX_TEXTURES && g_textures[texture].id != 0) {
        Texture2D *t = &g_textures[texture];
        /* The sampler belongs to the texture in OpenGL; set it when it changes. */
        const int filter = g_linear ? TEXTURE_FILTER_BILINEAR : TEXTURE_FILTER_POINT;
        const int wrap = g_wrap ? TEXTURE_WRAP_REPEAT : TEXTURE_WRAP_CLAMP;
        const int state = (filter + 1) * 16 + wrap + 1;
        if (g_tex_sampler[texture] != state) {
            rlDrawRenderBatchActive();
            SetTextureFilter(*t, filter);
            SetTextureWrap(*t, wrap);
            g_tex_sampler[texture] = state;
        }
        id = t->id;
    }
    rlSetTexture(id);
    rlBegin(RL_QUADS);
    rlColor4ub((unsigned char)(rgba >> 24), (unsigned char)(rgba >> 16), (unsigned char)(rgba >> 8),
               (unsigned char)rgba);
    for (i = 0; i < 4; i++) {
        const int c = order[i];
        rlTexCoord2f(uv[c * 2], flip ? 1.0f - uv[c * 2 + 1] : uv[c * 2 + 1]);
        rlVertex2f(xy[c * 2], xy[c * 2 + 1]);
    }
    rlEnd();
    rlSetTexture(0);
}

/* --- 3D ------------------------------------------------------------------------------
 * A shader of our own over a dynamic vertex buffer: clip-space positions as the core computed
 * them (XNA's depth range 0..w becomes OpenGL's -w..w), BasicEffect's pixel stage (texture *
 * diffuse, + specular * alpha, fog), depth test LessEqual. */
#define GL_LINES_ 0x0001
#define GL_TRIANGLES_ 0x0004
#define GL_LEQUAL_ 0x0203
extern void glDrawArrays(unsigned int mode, int first, int count);
extern void glDepthFunc(unsigned int func);
extern void glDepthMask(unsigned char flag);
extern void glEnable(unsigned int cap);
extern void glDisable(unsigned int cap);
extern void glTexParameteri(unsigned int target, unsigned int pname, int param);
#define GL_TEXTURE_CUBE_MAP_ 0x8513
#define GL_TEXTURE_MIN_FILTER_ 0x2801
#define GL_TEXTURE_MAG_FILTER_ 0x2800
#define GL_TEXTURE_WRAP_S_ 0x2802
#define GL_TEXTURE_WRAP_T_ 0x2803
#define GL_LINEAR_ 0x2601
#define GL_NEAREST_ 0x2600
#define GL_REPEAT_ 0x2901
#define GL_CLAMP_TO_EDGE_ 0x812F

/* TextureCube: GL cube map ids (0: free) */
#define MAX_CUBES 32
static unsigned int g_cubes[MAX_CUBES];
static bool         g_env_bound;

uint32_t mgrt_gfx_cube_load(int size, const uint8_t *rgba)
{
    uint32_t i;
    for (i = 0; i < MAX_CUBES && g_cubes[i] != 0; i++) {}
    if (i == MAX_CUBES) return MGRT_NONE32;
    rlDrawRenderBatchActive();
    g_cubes[i] = rlLoadTextureCubemap(rgba, size, PIXELFORMAT_UNCOMPRESSED_R8G8B8A8, 1);
    return g_cubes[i] != 0 ? i : MGRT_NONE32;
}

void mgrt_gfx_cube_unload(uint32_t cube)
{
    if (g_closed || cube >= MAX_CUBES || g_cubes[cube] == 0) return;
    rlUnloadTexture(g_cubes[cube]);
    g_cubes[cube] = 0;
}

static const char *g_vs3d =
    "#version 330\n"
    "layout(location = 0) in vec4 aPos;\n"
    "layout(location = 1) in vec2 aUv;\n"
    "layout(location = 2) in vec4 aDiffuse;\n"
    "layout(location = 3) in vec4 aSpecular;\n"
    "layout(location = 4) in vec2 aUv2;\n"
    "layout(location = 5) in vec4 aEnv;\n"
    "out vec2 uv; out vec4 diffuse; out vec4 specular; out vec2 uv2; out vec4 env;\n"
    "void main() {\n"
    "    uv = aUv; diffuse = aDiffuse; specular = aSpecular; uv2 = aUv2; env = aEnv;\n"
    "    gl_Position = vec4(aPos.x, aPos.y, 2.0 * aPos.z - aPos.w, aPos.w);\n"
    "}\n";
static const char *g_fs3d =
    "#version 330\n"
    "in vec2 uv; in vec4 diffuse; in vec4 specular; in vec2 uv2; in vec4 env;\n"
    "uniform samplerCube envMap; uniform int envMode; uniform vec3 envSpecular;\n"
    "uniform sampler2D tex; uniform int textured; uniform vec3 fogColor;\n"
    "uniform int alphaMode; uniform vec4 alphaTest;\n"
    "uniform sampler2D tex2; uniform int dual;\n"
    "out vec4 color;\n"
    "void main() {\n"
    "    vec4 c = diffuse;\n"
    "    if (textured != 0) c *= texture(tex, uv);\n"
    "    if (dual != 0) { vec4 o = texture(tex2, uv2); c.rgb *= 2.0 * o.rgb; c.a *= o.a; }\n"
    "    if (envMode != 0) { vec4 e = texture(envMap, env.xyz) * c.a; c.rgb = mix(c.rgb, e.rgb, env.w); c.rgb += envSpecular * e.a; }\n"
    "    if (alphaMode == 1 && ((c.a < alphaTest.x) ? alphaTest.z : alphaTest.w) < 0.0) discard;\n"
    "    if (alphaMode == 2 && ((abs(c.a - alphaTest.x) < alphaTest.y) ? alphaTest.z : alphaTest.w) < 0.0) discard;\n"
    "    c.rgb += specular.rgb * c.a;\n"
    "    c.rgb = mix(c.rgb, fogColor * c.a, specular.a);\n"
    "    color = c;\n"
    "}\n";

static unsigned int g_shader3d, g_vao3d, g_vbo3d;
static int          g_vbo3d_cap, g_loc_textured, g_loc_fog, g_loc_tex, g_loc_alpha_mode, g_loc_alpha_test, g_loc_tex2, g_loc_dual, g_loc_env_map, g_loc_env_mode, g_loc_env_specular;

static bool setup_3d(int count)
{
    if (g_shader3d == 0) {
        g_shader3d = rlLoadShaderProgram(g_vs3d, g_fs3d);
        if (g_shader3d == 0) return false;
        g_loc_textured = rlGetLocationUniform(g_shader3d, "textured");
        g_loc_fog = rlGetLocationUniform(g_shader3d, "fogColor");
        g_loc_tex = rlGetLocationUniform(g_shader3d, "tex");
        g_loc_alpha_mode = rlGetLocationUniform(g_shader3d, "alphaMode");
        g_loc_alpha_test = rlGetLocationUniform(g_shader3d, "alphaTest");
        g_loc_tex2 = rlGetLocationUniform(g_shader3d, "tex2");
        g_loc_dual = rlGetLocationUniform(g_shader3d, "dual");
        g_loc_env_map = rlGetLocationUniform(g_shader3d, "envMap");
        g_loc_env_mode = rlGetLocationUniform(g_shader3d, "envMode");
        g_loc_env_specular = rlGetLocationUniform(g_shader3d, "envSpecular");
    }
    if (count > g_vbo3d_cap) {
        int cap = g_vbo3d_cap > 0 ? g_vbo3d_cap : 1024;
        while (cap < count) cap *= 2;
        if (g_vao3d != 0) { rlUnloadVertexBuffer(g_vbo3d); rlUnloadVertexArray(g_vao3d); }
        g_vao3d = rlLoadVertexArray();
        rlEnableVertexArray(g_vao3d);
        g_vbo3d = rlLoadVertexBuffer(NULL, cap * (int)sizeof(MgrtVertex3D), true);
        rlSetVertexAttribute(0, 4, RL_FLOAT, false, sizeof(MgrtVertex3D), 0);
        rlEnableVertexAttribute(0);
        rlSetVertexAttribute(1, 2, RL_FLOAT, false, sizeof(MgrtVertex3D), 16);
        rlEnableVertexAttribute(1);
        rlSetVertexAttribute(2, 4, RL_FLOAT, false, sizeof(MgrtVertex3D), 24);
        rlEnableVertexAttribute(2);
        rlSetVertexAttribute(3, 4, RL_FLOAT, false, sizeof(MgrtVertex3D), 40);
        rlEnableVertexAttribute(3);
        rlSetVertexAttribute(4, 2, RL_FLOAT, false, sizeof(MgrtVertex3D), 56);
        rlEnableVertexAttribute(4);
        rlSetVertexAttribute(5, 4, RL_FLOAT, false, sizeof(MgrtVertex3D), 64);
        rlEnableVertexAttribute(5);
        rlDisableVertexArray();
        g_vbo3d_cap = cap;
    }
    return true;
}

/* The game's SamplerState on a texture (OpenGL keeps filter and wrap per texture). */
static void sampler_for(uint32_t texture, bool linear, bool repeat)
{
    Texture2D *t = &g_textures[texture];
    const int filter = linear ? TEXTURE_FILTER_BILINEAR : TEXTURE_FILTER_POINT;
    const int wrap = repeat ? TEXTURE_WRAP_REPEAT : TEXTURE_WRAP_CLAMP;
    const int sampler = (filter + 1) * 16 + wrap + 1;
    if (g_tex_sampler[texture] != sampler) {
        SetTextureFilter(*t, filter);
        SetTextureWrap(*t, wrap);
        g_tex_sampler[texture] = sampler;
    }
}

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
    int textured = 0, dual = 0, i;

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
    if (texture < MAX_TEXTURES && g_is_rt[texture])   /* a render target: rows bottom up */
        for (i = 0; i < count; i++) v[i].v = 1.0f - v[i].v;
    if (state->texture2 < MAX_TEXTURES && g_is_rt[state->texture2])
        for (i = 0; i < count; i++) v[i].v2 = 1.0f - v[i].v2;
    rlDrawRenderBatchActive();   /* quads before this draw */
    if (!setup_3d(count)) return;
    if (texture < MAX_TEXTURES && g_textures[texture].id != 0) {
        sampler_for(texture, g_linear, g_wrap);
        textured = 1;
    }
    if (state->texture2 < MAX_TEXTURES && g_textures[state->texture2].id != 0) {
        sampler_for(state->texture2, state->linear2, state->wrap2);
        dual = 1;
    }
    rlViewport((int)state->viewport[0], g_cur_h - (int)(state->viewport[1] + state->viewport[3]),
               (int)state->viewport[2], (int)state->viewport[3]);
    if (state->depth != MGRT_DEPTH_NONE) {
        rlEnableDepthTest();
        glDepthFunc(GL_LEQUAL_);
        glDepthMask(state->depth == MGRT_DEPTH_WRITE ? 1 : 0);
    }
    rlEnableShader(g_shader3d);
    rlSetUniform(g_loc_textured, &textured, RL_SHADER_UNIFORM_INT, 1);
    rlSetUniform(g_loc_fog, state->fog_color, RL_SHADER_UNIFORM_VEC3, 1);
    rlSetUniform(g_loc_alpha_mode, &state->alpha_mode, RL_SHADER_UNIFORM_INT, 1);
    rlSetUniform(g_loc_alpha_test, state->alpha_test, RL_SHADER_UNIFORM_VEC4, 1);
    rlSetUniform(g_loc_dual, &dual, RL_SHADER_UNIFORM_INT, 1);
    {
        /* every sampler on its own unit, also unused ones: a samplerCube and a sampler2D on one
         * unit make GL reject the draw */
        int units[3] = { 0, 1, 2 };
        rlSetUniform(g_loc_tex, &units[0], RL_SHADER_UNIFORM_SAMPLER2D, 1);
        rlSetUniform(g_loc_tex2, &units[1], RL_SHADER_UNIFORM_SAMPLER2D, 1);
        rlSetUniform(g_loc_env_map, &units[2], RL_SHADER_UNIFORM_SAMPLER2D, 1);
    }
    {
        int env = state->env_map != MGRT_NONE32 && state->env_is_cube && state->env_map < MAX_CUBES && g_cubes[state->env_map] != 0;
        rlSetUniform(g_loc_env_mode, &env, RL_SHADER_UNIFORM_INT, 1);
        rlSetUniform(g_loc_env_specular, state->env_specular, RL_SHADER_UNIFORM_VEC3, 1);
        if (env) {
            int slot = 2;
            rlActiveTextureSlot(2);
            rlEnableTextureCubemap(g_cubes[state->env_map]);
            /* raylib turns seamless cube maps on, MonoGame does not (filtering across a face edge) */
            glDisable(0x884F);   /* GL_TEXTURE_CUBE_MAP_SEAMLESS */
            /* SamplerStates[1], as MonoGame's EnvironmentMapEffect samples it */
            glTexParameteri(GL_TEXTURE_CUBE_MAP_, GL_TEXTURE_MIN_FILTER_, state->linear2 ? GL_LINEAR_ : GL_NEAREST_);
            glTexParameteri(GL_TEXTURE_CUBE_MAP_, GL_TEXTURE_MAG_FILTER_, state->linear2 ? GL_LINEAR_ : GL_NEAREST_);
            glTexParameteri(GL_TEXTURE_CUBE_MAP_, GL_TEXTURE_WRAP_S_, state->wrap2 ? GL_REPEAT_ : GL_CLAMP_TO_EDGE_);
            glTexParameteri(GL_TEXTURE_CUBE_MAP_, GL_TEXTURE_WRAP_T_, state->wrap2 ? GL_REPEAT_ : GL_CLAMP_TO_EDGE_);
            glTexParameteri(GL_TEXTURE_CUBE_MAP_, 0x8072 /* GL_TEXTURE_WRAP_R */, state->wrap2 ? GL_REPEAT_ : GL_CLAMP_TO_EDGE_);
            rlSetUniform(g_loc_env_map, &slot, RL_SHADER_UNIFORM_SAMPLER2D, 1);
            g_env_bound = true;
        }
    }
    if (dual) {
        int slot = 1;
        rlActiveTextureSlot(1);
        rlEnableTexture(g_textures[state->texture2].id);
        rlSetUniform(g_loc_tex2, &slot, RL_SHADER_UNIFORM_SAMPLER2D, 1);
    }
    if (textured) {
        int slot = 0;
        rlActiveTextureSlot(0);
        rlEnableTexture(g_textures[texture].id);
        rlSetUniform(g_loc_tex, &slot, RL_SHADER_UNIFORM_SAMPLER2D, 1);
    }
    rlEnableVertexArray(g_vao3d);
    rlUpdateVertexBuffer(g_vbo3d, v, count * (int)sizeof(MgrtVertex3D), 0);
    glDrawArrays(primitive == MGRT_PRIM_LINES ? GL_LINES_ : GL_TRIANGLES_, 0, count);
    rlDisableVertexArray();
    if (textured) rlDisableTexture();
    if (dual) {
        rlActiveTextureSlot(1);
        rlDisableTexture();
        rlActiveTextureSlot(0);
    }
    if (g_env_bound) {
        rlActiveTextureSlot(2);
        rlDisableTextureCubemap();
        rlActiveTextureSlot(0);
        g_env_bound = false;
    }
    rlDisableShader();
    if (state->depth != MGRT_DEPTH_NONE) {
        glDepthMask(1);   /* the clear at the next frame writes depth */
        rlDisableDepthTest();
    }
    rlViewport(0, 0, g_cur_w, g_cur_h);
}
