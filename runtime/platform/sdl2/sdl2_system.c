/* SDL2 platform layer: the window, time, output, the keyboard, the mouse, game controllers
 * and saves. The graphics are in sdl2_gl.c (OpenGL ES 2.0), the sound in sdl2_audio.c. It reads
 * the PC's packages (`xnapipe --platform pc`) and is what the web build (Emscripten) runs on.
 *
 * A port to something else SDL2 runs on needs its compiler and libraries in the Makefile; what
 * differs here is under __EMSCRIPTEN__:
 * - the browser shows a frame when the program gives way to it, so the end of a frame waits
 *   for the browser's next one (requestAnimationFrame; the build uses Asyncify for that);
 * - saves are in /save, kept in the browser's IndexedDB. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include <SDL.h>

#ifdef __EMSCRIPTEN__
#include <emscripten.h>
#endif

#include "../../core/mgrt_platform.h"
#include "sdl2_gfx.h"

uint8_t mgrt_plat_id(void)
{
    return MGRT_PLATFORM_PC;   /* the PC's packages */
}

#ifdef __EMSCRIPTEN__
EM_ASYNC_JS(void, web_mount_saves, (void), {
    FS.mkdir('/save');
    FS.mount(IDBFS, {}, '/save');
    await new Promise(function (done) { FS.syncfs(true, function () { done(); }); });
});
/* Waits until it is written: when the program ends, the database is closed at once. */
EM_ASYNC_JS(void, web_sync_saves, (void), {
    await new Promise(function (done) { FS.syncfs(false, function () { done(); }); });
});
EM_ASYNC_JS(void, web_next_frame, (void), {
    await new Promise(function (done) { requestAnimationFrame(done); });
});
#endif

void mgrt_plat_boot(void)
{
#ifdef __EMSCRIPTEN__
    web_mount_saves();
#endif
}

static bool g_quit;

/* --- the window ------------------------------------------------------------------------------
 * It has the size of the game's back buffer, as with MonoGame on the PC. A back buffer that
 * does not fit on the monitor gets a smaller window and the scaling layer shrinks the frame,
 * except in the test mode (MGRT_FRAMES), whose screenshots must have the back buffer's size.
 * MGRT_WINDOW=WxH sets the window size. */
static void window_size(int *width, int *height)
{
    const char *window = getenv("MGRT_WINDOW");
    SDL_Rect    room;
    int         w = 0, h = 0;

    if (*width <= 0 || *height <= 0) {
        *width = MGRT_SCREEN_WIDTH;
        *height = MGRT_SCREEN_HEIGHT;
    }
    if (window != NULL && sscanf(window, "%dx%d", &w, &h) == 2 && w > 0 && h > 0) {
        *width = w;
        *height = h;
        return;
    }
    if (getenv("MGRT_FRAMES") == NULL && SDL_GetDisplayUsableBounds(0, &room) == 0) {
        const int mw = room.w * 9 / 10, mh = room.h * 9 / 10;
        if (mw > 0 && mh > 0 && (*width > mw || *height > mh)) {
            const float sx = (float)mw / (float)*width, sy = (float)mh / (float)*height, s = sx < sy ? sx : sy;
            *width = (int)((float)*width * s);
            *height = (int)((float)*height * s);
        }
    }
}

bool mgrt_plat_init(const char *title, int width, int height)
{
    if (SDL_Init(SDL_INIT_VIDEO | SDL_INIT_GAMECONTROLLER) != 0) {
        fprintf(stderr, "mgrt: SDL: %s\n", SDL_GetError());
        return false;
    }
    window_size(&width, &height);
    if (!sdl2_gfx_init(title, width, height)) return false;
    sdl2_audio_init();
    return true;
}

void mgrt_plat_resize(int width, int height)
{
    window_size(&width, &height);
    SDL_SetWindowSize(sdl2_gfx_window(), width, height);
    SDL_SetWindowPosition(sdl2_gfx_window(), SDL_WINDOWPOS_CENTERED, SDL_WINDOWPOS_CENTERED);
    sdl2_gfx_resized();
}

void mgrt_plat_shutdown(void)
{
    sdl2_audio_shutdown();
    sdl2_gfx_shutdown();
    SDL_Quit();
}

bool mgrt_plat_should_quit(void)
{
    return g_quit;
}

uint64_t mgrt_plat_time_us(void)
{
    static uint64_t start, frequency;
    if (frequency == 0) {
        frequency = SDL_GetPerformanceFrequency();
        start = SDL_GetPerformanceCounter();
    }
    return (uint64_t)((double)(SDL_GetPerformanceCounter() - start) * 1000000.0 / (double)frequency);
}

void mgrt_plat_log(const char *text)
{
    /* Console.WriteLine (IL2C) writes wide characters, which makes stdout wide-oriented:
     * from then on glibc drops narrow output silently */
    if (fwide(stdout, 0) > 0) fwprintf(stdout, L"%s", text);
    else fputs(text, stdout);
    fflush(stdout);
}

/* --- input ----------------------------------------------------------------------------------- */

#define MAX_PADS 4

static SDL_GameController *g_pads[MAX_PADS];
static int32_t             g_wheel, g_hwheel;

static void pad_added(int device)
{
    int i;
    for (i = 0; i < MAX_PADS && g_pads[i] != NULL; i++) {}
    if (i < MAX_PADS && SDL_IsGameController(device)) g_pads[i] = SDL_GameControllerOpen(device);
}

static void pad_removed(SDL_JoystickID id)
{
    int i;
    for (i = 0; i < MAX_PADS; i++) {
        if (g_pads[i] != NULL && SDL_JoystickInstanceID(SDL_GameControllerGetJoystick(g_pads[i])) == id) {
            SDL_GameControllerClose(g_pads[i]);
            g_pads[i] = NULL;
        }
    }
}

static void events(void)
{
    SDL_Event e;
    while (SDL_PollEvent(&e)) {
        switch (e.type) {
        case SDL_QUIT:                    g_quit = true; break;
        case SDL_CONTROLLERDEVICEADDED:   pad_added(e.cdevice.which); break;
        case SDL_CONTROLLERDEVICEREMOVED: pad_removed(e.cdevice.which); break;
        case SDL_MOUSEWHEEL:              /* 120 per notch, as XNA */
            g_wheel += e.wheel.y * 120;
            g_hwheel += e.wheel.x * 120;
            break;
        default: break;
        }
    }
}

/* Shows the frame and waits: the vertical blank where the driver does that, and never less
 * than a sixtieth of a second after the frame before (a faster monitor, no vertical sync). */
void sdl2_frame_end(void)
{
    static uint64_t last;
    uint64_t        now;
    SDL_GL_SwapWindow(sdl2_gfx_window());
#ifdef __EMSCRIPTEN__
    web_next_frame();
#endif
    now = mgrt_plat_time_us();
    if (getenv("MGRT_FRAMES") == NULL && last != 0 && now - last < 16000u) {
#ifndef __EMSCRIPTEN__
        SDL_Delay((uint32_t)((16600u - (now - last)) / 1000u));
#endif
        now = mgrt_plat_time_us();
    }
    last = now;
    events();
}

void mgrt_plat_input_frame(void)
{
}

/* XNA Buttons bits (MonoGame 3.5 values). */
static const struct { SDL_GameControllerButton sdl; uint32_t xna; } g_pad_buttons[] = {
    { SDL_CONTROLLER_BUTTON_DPAD_UP, 1 }, { SDL_CONTROLLER_BUTTON_DPAD_DOWN, 2 },
    { SDL_CONTROLLER_BUTTON_DPAD_LEFT, 4 }, { SDL_CONTROLLER_BUTTON_DPAD_RIGHT, 8 },
    { SDL_CONTROLLER_BUTTON_START, 16 }, { SDL_CONTROLLER_BUTTON_BACK, 32 },
    { SDL_CONTROLLER_BUTTON_LEFTSTICK, 64 }, { SDL_CONTROLLER_BUTTON_RIGHTSTICK, 128 },
    { SDL_CONTROLLER_BUTTON_LEFTSHOULDER, 256 }, { SDL_CONTROLLER_BUTTON_RIGHTSHOULDER, 512 },
    { SDL_CONTROLLER_BUTTON_GUIDE, 2048 },
    { SDL_CONTROLLER_BUTTON_A, 4096 }, { SDL_CONTROLLER_BUTTON_B, 8192 },
    { SDL_CONTROLLER_BUTTON_X, 16384 }, { SDL_CONTROLLER_BUTTON_Y, 32768 },
};

static float axis(SDL_GameController *pad, SDL_GameControllerAxis which)
{
    const float v = (float)SDL_GameControllerGetAxis(pad, which) / 32767.0f;
    return v < -1.0f ? -1.0f : v;
}

void mgrt_plat_pad_state(int index, MgrtPadState *out)
{
    SDL_GameController *pad = index >= 0 && index < MAX_PADS ? g_pads[index] : NULL;
    size_t              i;

    if (pad == NULL) return;
    out->connected = true;
    /* SDL maps every controller to the Xbox layout */
    out->has = MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y | MGRT_HAS_RIGHT_X | MGRT_HAS_RIGHT_Y |
               MGRT_HAS_LEFT_TRIGGER | MGRT_HAS_RIGHT_TRIGGER;
    for (i = 0; i < sizeof(g_pad_buttons) / sizeof(g_pad_buttons[0]); i++) {
        out->has |= g_pad_buttons[i].xna;
        if (SDL_GameControllerGetButton(pad, g_pad_buttons[i].sdl)) out->buttons |= g_pad_buttons[i].xna;
    }
    out->left_x = axis(pad, SDL_CONTROLLER_AXIS_LEFTX);
    out->left_y = -axis(pad, SDL_CONTROLLER_AXIS_LEFTY);   /* XNA: up is positive */
    out->right_x = axis(pad, SDL_CONTROLLER_AXIS_RIGHTX);
    out->right_y = -axis(pad, SDL_CONTROLLER_AXIS_RIGHTY);
    out->left_trigger = axis(pad, SDL_CONTROLLER_AXIS_TRIGGERLEFT);
    out->right_trigger = axis(pad, SDL_CONTROLLER_AXIS_TRIGGERRIGHT);
#if SDL_VERSION_ATLEAST(2, 0, 18)
    out->vibration = SDL_GameControllerHasRumble(pad) == SDL_TRUE;
#endif
}

bool mgrt_plat_pad_vibrate(int index, float left, float right)
{
    SDL_GameController *pad = index >= 0 && index < MAX_PADS ? g_pads[index] : NULL;
    if (pad == NULL) return false;
    if (left < 0.0f) left = 0.0f;
    if (left > 1.0f) left = 1.0f;
    if (right < 0.0f) right = 0.0f;
    if (right > 1.0f) right = 1.0f;
    /* until the next call: SDL wants a duration */
    return SDL_GameControllerRumble(pad, (Uint16)(left * 65535.0f), (Uint16)(right * 65535.0f),
                                    left > 0.0f || right > 0.0f ? 3600000u : 0u) == 0;
}

void mgrt_plat_mouse_state(MgrtMouseState *out)
{
    int          x = 0, y = 0;
    const Uint32 b = SDL_GetMouseState(&x, &y);
    out->present = true;
    out->x = (float)x;
    out->y = (float)y;
    out->buttons = ((b & SDL_BUTTON_LMASK) ? 1u : 0u) | ((b & SDL_BUTTON_RMASK) ? 2u : 0u) |
                   ((b & SDL_BUTTON_MMASK) ? 4u : 0u) | ((b & SDL_BUTTON_X1MASK) ? 8u : 0u) |
                   ((b & SDL_BUTTON_X2MASK) ? 16u : 0u);
    out->wheel = g_wheel;
    out->hwheel = g_hwheel;
}

void mgrt_plat_mouse_set(float x, float y)
{
    SDL_WarpMouseInWindow(sdl2_gfx_window(), (int)x, (int)y);
}

void mgrt_plat_mouse_visible(bool visible)
{
    SDL_ShowCursor(visible ? SDL_ENABLE : SDL_DISABLE);
}

/* XNA Keys (Windows virtual key codes) to SDL's scancodes (the place of a key, as raylib's
 * key codes in the PC layer). Letters, digits and space are computed; the rest is in this
 * table. */
static const struct { uint8_t xna; SDL_Scancode sdl; } g_keys[] = {
    { 8, SDL_SCANCODE_BACKSPACE }, { 9, SDL_SCANCODE_TAB }, { 13, SDL_SCANCODE_RETURN }, { 19, SDL_SCANCODE_PAUSE },
    { 20, SDL_SCANCODE_CAPSLOCK }, { 27, SDL_SCANCODE_ESCAPE }, { 33, SDL_SCANCODE_PAGEUP }, { 34, SDL_SCANCODE_PAGEDOWN },
    { 35, SDL_SCANCODE_END }, { 36, SDL_SCANCODE_HOME }, { 37, SDL_SCANCODE_LEFT }, { 38, SDL_SCANCODE_UP },
    { 39, SDL_SCANCODE_RIGHT }, { 40, SDL_SCANCODE_DOWN }, { 44, SDL_SCANCODE_PRINTSCREEN }, { 45, SDL_SCANCODE_INSERT },
    { 46, SDL_SCANCODE_DELETE },
    { 96, SDL_SCANCODE_KP_0 }, { 97, SDL_SCANCODE_KP_1 }, { 98, SDL_SCANCODE_KP_2 }, { 99, SDL_SCANCODE_KP_3 },
    { 100, SDL_SCANCODE_KP_4 }, { 101, SDL_SCANCODE_KP_5 }, { 102, SDL_SCANCODE_KP_6 }, { 103, SDL_SCANCODE_KP_7 },
    { 104, SDL_SCANCODE_KP_8 }, { 105, SDL_SCANCODE_KP_9 }, { 106, SDL_SCANCODE_KP_MULTIPLY }, { 107, SDL_SCANCODE_KP_PLUS },
    { 109, SDL_SCANCODE_KP_MINUS }, { 110, SDL_SCANCODE_KP_PERIOD }, { 111, SDL_SCANCODE_KP_DIVIDE },
    { 112, SDL_SCANCODE_F1 }, { 113, SDL_SCANCODE_F2 }, { 114, SDL_SCANCODE_F3 }, { 115, SDL_SCANCODE_F4 },
    { 116, SDL_SCANCODE_F5 }, { 117, SDL_SCANCODE_F6 }, { 118, SDL_SCANCODE_F7 }, { 119, SDL_SCANCODE_F8 },
    { 120, SDL_SCANCODE_F9 }, { 121, SDL_SCANCODE_F10 }, { 122, SDL_SCANCODE_F11 }, { 123, SDL_SCANCODE_F12 },
    { 144, SDL_SCANCODE_NUMLOCKCLEAR }, { 145, SDL_SCANCODE_SCROLLLOCK },
    { 160, SDL_SCANCODE_LSHIFT }, { 161, SDL_SCANCODE_RSHIFT }, { 162, SDL_SCANCODE_LCTRL }, { 163, SDL_SCANCODE_RCTRL },
    { 164, SDL_SCANCODE_LALT }, { 165, SDL_SCANCODE_RALT }, { 91, SDL_SCANCODE_LGUI }, { 92, SDL_SCANCODE_RGUI },
    { 186, SDL_SCANCODE_SEMICOLON }, { 187, SDL_SCANCODE_EQUALS }, { 188, SDL_SCANCODE_COMMA }, { 189, SDL_SCANCODE_MINUS },
    { 190, SDL_SCANCODE_PERIOD }, { 191, SDL_SCANCODE_SLASH }, { 192, SDL_SCANCODE_GRAVE }, { 219, SDL_SCANCODE_LEFTBRACKET },
    { 220, SDL_SCANCODE_BACKSLASH }, { 221, SDL_SCANCODE_RIGHTBRACKET }, { 222, SDL_SCANCODE_APOSTROPHE },
};

bool mgrt_plat_key_down(int xna_key)
{
    const Uint8 *keys = SDL_GetKeyboardState(NULL);
    size_t       i;

    if (xna_key >= 'A' && xna_key <= 'Z') return keys[SDL_SCANCODE_A + (xna_key - 'A')] != 0;
    if (xna_key >= '1' && xna_key <= '9') return keys[SDL_SCANCODE_1 + (xna_key - '1')] != 0;
    if (xna_key == '0') return keys[SDL_SCANCODE_0] != 0;
    if (xna_key == ' ') return keys[SDL_SCANCODE_SPACE] != 0;
    for (i = 0; i < sizeof(g_keys) / sizeof(g_keys[0]); i++) {
        if (g_keys[i].xna == xna_key) return keys[g_keys[i].sdl] != 0;
    }
    return false;
}

/* --- screenshot ------------------------------------------------------------------------------
 * A PNG with the pixels stored as they are (deflate's "stored" blocks): the tests compare it,
 * nobody keeps it. */
static uint32_t g_crc_table[256];

static uint32_t crc32_of(uint32_t crc, const uint8_t *data, size_t size)
{
    size_t i;
    if (g_crc_table[1] == 0) {
        uint32_t n, k;
        for (n = 0; n < 256; n++) {
            uint32_t c = n;
            for (k = 0; k < 8; k++) c = (c & 1u) ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            g_crc_table[n] = c;
        }
    }
    for (i = 0; i < size; i++) crc = g_crc_table[(crc ^ data[i]) & 255u] ^ (crc >> 8);
    return crc;
}

static bool chunk(FILE *f, const char *type, const uint8_t *data, uint32_t size)
{
    const uint8_t head[8] = { (uint8_t)(size >> 24), (uint8_t)(size >> 16), (uint8_t)(size >> 8), (uint8_t)size,
                              (uint8_t)type[0], (uint8_t)type[1], (uint8_t)type[2], (uint8_t)type[3] };
    uint32_t      crc = crc32_of(0xFFFFFFFFu, head + 4, 4);
    uint8_t       tail[4];
    if (size > 0) crc = crc32_of(crc, data, size);
    crc ^= 0xFFFFFFFFu;
    tail[0] = (uint8_t)(crc >> 24); tail[1] = (uint8_t)(crc >> 16); tail[2] = (uint8_t)(crc >> 8); tail[3] = (uint8_t)crc;
    return fwrite(head, 1, 8, f) == 8 && (size == 0 || fwrite(data, 1, size, f) == size) && fwrite(tail, 1, 4, f) == 4;
}

bool mgrt_plat_screenshot(const char *path)
{
    static const uint8_t magic[8] = { 0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A };
    int      width = 0, height = 0, y;
    uint8_t *rgba = sdl2_gfx_read_screen(&width, &height);
    const size_t row = rgba != NULL ? (size_t)width * 4u + 1u : 0u;   /* a filter byte, then the pixels */
    uint8_t *z, *p, header[13];
    uint32_t a = 1, b = 0;
    FILE    *f;
    bool     ok;

    if (rgba == NULL || row > 65535u) { free(rgba); return false; }
    /* zlib: two bytes, one stored block per row (5 bytes each), Adler-32 */
    z = (uint8_t *)malloc(2u + (row + 5u) * (size_t)height + 4u);
    f = z != NULL ? fopen(path, "wb") : NULL;
    if (f == NULL) { free(z); free(rgba); return false; }
    p = z;
    *p++ = 0x78; *p++ = 0x01;
    for (y = 0; y < height; y++) {
        size_t i;
        *p++ = y == height - 1 ? 1 : 0;
        *p++ = (uint8_t)row; *p++ = (uint8_t)(row >> 8);
        *p++ = (uint8_t)~row; *p++ = (uint8_t)(~row >> 8);
        p[0] = 0;
        memcpy(p + 1, rgba + (size_t)y * (size_t)width * 4u, (size_t)width * 4u);
        for (i = 0; i < row; i++) {
            a = (a + p[i]) % 65521u;
            b = (b + a) % 65521u;
        }
        p += row;
    }
    *p++ = (uint8_t)(b >> 8); *p++ = (uint8_t)b; *p++ = (uint8_t)(a >> 8); *p++ = (uint8_t)a;
    header[0] = (uint8_t)(width >> 24); header[1] = (uint8_t)(width >> 16); header[2] = (uint8_t)(width >> 8); header[3] = (uint8_t)width;
    header[4] = (uint8_t)(height >> 24); header[5] = (uint8_t)(height >> 16); header[6] = (uint8_t)(height >> 8); header[7] = (uint8_t)height;
    header[8] = 8; header[9] = 6; header[10] = 0; header[11] = 0; header[12] = 0;   /* 8 bits, RGBA */
    ok = fwrite(magic, 1, 8, f) == 8 && chunk(f, "IHDR", header, 13) && chunk(f, "IDAT", z, (uint32_t)(p - z)) &&
         chunk(f, "IEND", NULL, 0);
    ok = fclose(f) == 0 && ok;
    free(z);
    free(rgba);
    return ok;
}

/* --- saves -----------------------------------------------------------------------------------
 * One file: MGRT_SAVE if set, else save.bin next to the data directory, as on the PC; in the
 * browser /save/save.bin, which is kept in IndexedDB. Written to a temporary file and renamed,
 * so a crash while saving leaves the previous saves. */
static void save_path(char *out, size_t size)
{
    const char *path = getenv("MGRT_SAVE");
    const char *data = getenv("MGRT_DATA");
    if (path != NULL) { snprintf(out, size, "%s", path); return; }
#ifdef __EMSCRIPTEN__
    (void)data;
    snprintf(out, size, "/save/save.bin");
#else
    snprintf(out, size, "%s/../save.bin", data != NULL ? data : "data");
#endif
}

bool mgrt_plat_save_load(void **data, uint32_t *size)
{
    char  path[512];
    FILE *f;
    long  n;
    void *block;

    save_path(path, sizeof(path));
    f = fopen(path, "rb");
    if (f == NULL) return false;
    fseek(f, 0, SEEK_END);
    n = ftell(f);
    fseek(f, 0, SEEK_SET);
    block = malloc(n > 0 ? (size_t)n : 1u);
    if (block == NULL || (n > 0 && fread(block, 1, (size_t)n, f) != (size_t)n)) {
        free(block);
        fclose(f);
        return false;
    }
    fclose(f);
    *data = block;
    *size = (uint32_t)n;
    return true;
}

bool mgrt_plat_save_store(const void *data, uint32_t size)
{
    char  path[512], tmp[520];
    FILE *f;
    bool  ok;

    save_path(path, sizeof(path));
    snprintf(tmp, sizeof(tmp), "%s.tmp", path);
    f = fopen(tmp, "wb");
    if (f == NULL) return false;
    ok = fwrite(data, 1, size, f) == size;
    ok = fclose(f) == 0 && ok;
    if (ok) ok = rename(tmp, path) == 0;
    if (!ok) remove(tmp);
#ifdef __EMSCRIPTEN__
    if (ok) web_sync_saves();   /* into IndexedDB */
#endif
    return ok;
}
