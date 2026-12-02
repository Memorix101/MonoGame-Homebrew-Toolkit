/* Wii platform layer on libogc (devkitPro): start-up, time, debug output, input and saves
 * (adapted from the Godot Retro Runtime's wii_system.c). The graphics are in wii_gx.c, the
 * sound in wii_audio.c.
 *
 * Files are on the SD card in the front of the console, through libfat: the game's folder is
 * sd:/apps/<game>/ (boot.dol, which the Homebrew Channel lists, meta.xml, data/ with the
 * package). Leaving the program: HOME on a Wii Remote (or a Classic Controller), the console's
 * reset or power button; the program then returns to the loader that started it.
 *
 * Output: printf goes nowhere on the console itself. MGRT_WII_LOG (WII_DEFS) sends it to the
 * debug output (Dolphin's log, OSReport), MGRT_WII_LOGFILE into log.txt in the game's folder. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <fat.h>
#include <gccore.h>
#include <ogc/lwp_watchdog.h>
#include <wiiuse/wpad.h>

#include "../../core/mgrt_platform.h"
#include "wii_gfx.h"

#ifndef MGRT_DATA_DIR
#define MGRT_DATA_DIR "sd:/apps/mgrt/data"
#endif

uint8_t mgrt_plat_id(void)
{
    return MGRT_PLATFORM_WII;
}

/* --- leaving ------------------------------------------------------------------------------ */

static volatile bool g_quit;

static void on_reset(u32 irq, void *context)
{
    (void)irq; (void)context;
    g_quit = true;
}

static void on_power(void)
{
    g_quit = true;
}

static void on_remote_power(s32 chan)
{
    (void)chan;
    g_quit = true;
}

/* --- start, time, output -------------------------------------------------------------------- */

/* The game's folder: the data directory without its last part ("sd:/apps/<game>"). */
static void game_folder(char *out, size_t size)
{
    char *slash;
    snprintf(out, size, "%s", MGRT_DATA_DIR);
    slash = strrchr(out, '/');
    if (slash != NULL) *slash = 0;
}

void mgrt_plat_boot(void)
{
#ifdef MGRT_WII_LOG
    SYS_STDIO_Report(true);   /* printf to the debug output (Dolphin: OSREPORT in its log) */
#endif
    /* the card the package is on; without one the package is not found, which says so */
    if (!fatInitDefault()) mgrt_plat_log("mgrt: no SD card\n");
#ifdef MGRT_WII_LOGFILE
    {
        char path[256];
        game_folder(path, sizeof(path));
        strncat(path, "/log.txt", sizeof(path) - strlen(path) - 1);
        freopen(path, "w", stdout);
    }
#endif
}

bool mgrt_plat_init(const char *title, int width, int height)
{
    (void)title; (void)width; (void)height;
    if (!wii_gfx_init()) return false;
    PAD_Init();
    WPAD_Init();
    WPAD_SetPowerButtonCallback(on_remote_power);
    {   /* the first Wii Remote's pointer is the mouse, in screen pixels */
        int w, h;
        mgrt_gfx_screen_size(&w, &h);
        WPAD_SetDataFormat(WPAD_CHAN_0, WPAD_FMT_BTNS_ACC_IR);
        WPAD_SetVRes(WPAD_CHAN_0, (u32)w, (u32)h);
    }
    SYS_SetPowerCallback(on_power);
    SYS_SetResetCallback(on_reset);
    wii_audio_init();
    return true;
}

void mgrt_plat_shutdown(void)
{
    int i;
    for (i = 0; i < 4; i++) {
        PAD_ControlMotor(i, PAD_MOTOR_STOP);
        WPAD_Rumble(i, 0);
    }
    wii_audio_shutdown();
    wii_gfx_shutdown();
    fflush(stdout);
    WPAD_Shutdown();
    exit(0);   /* back to the loader (the Homebrew Channel) */
}

bool mgrt_plat_should_quit(void)
{
    return g_quit;
}

uint64_t mgrt_plat_time_us(void)
{
    return (uint64_t)ticks_to_microsecs(gettime());
}

void mgrt_plat_log(const char *text)
{
    fputs(text, stdout);
    fflush(stdout);
}

bool mgrt_plat_screenshot(const char *path)
{
    (void)path;
    return false;
}

/* The screen is fixed whatever the back buffer: the core's scaling layer adapts. */
void mgrt_plat_resize(int width, int height)
{
    (void)width; (void)height;
}

/* --- input ---------------------------------------------------------------------------------
 * Pad i is the GameCube pad in port i and Wii Remote i together, in XNA's Buttons bits. The
 * GameCube pad by its names (A, B, X, Y, Start; Z is the right shoulder, the triggers are
 * the triggers, the C stick the right stick). A Wii Remote on its own is held sideways (2 is
 * A, 1 is B, the cross turned); with a Nunchuk it is held upright (A, B, C as X, Z as Y, the
 * Nunchuk's stick); a Classic Controller by its names (ZL, ZR the shoulders, L, R the
 * triggers). Minus is Back, Plus Start; HOME quits. The first Remote's pointer is also the
 * mouse (see mgrt_plat_mouse_state). */

#define XB_UP     0x0001u
#define XB_DOWN   0x0002u
#define XB_LEFT   0x0004u
#define XB_RIGHT  0x0008u
#define XB_START  0x0010u
#define XB_BACK   0x0020u
#define XB_LS     0x0100u
#define XB_RS     0x0200u
#define XB_A      0x1000u
#define XB_B      0x2000u
#define XB_X      0x4000u
#define XB_Y      0x8000u

static uint32_t g_scanned_frame = 0xFFFFFFFFu, g_frame;
static uint32_t g_gc_connected;   /* a bit per GameCube port */

static float clamp1(float v)
{
    return v < -1.0f ? -1.0f : (v > 1.0f ? 1.0f : v);
}

/* A stick of something plugged into a Wii Remote, from its calibration. */
static void remote_stick(const joystick_t *js, float *x, float *y)
{
    const float cx = (float)js->center.x, cy = (float)js->center.y;
    const float rx = (float)(js->pos.x >= js->center.x ? js->max.x - js->center.x : js->center.x - js->min.x);
    const float ry = (float)(js->pos.y >= js->center.y ? js->max.y - js->center.y : js->center.y - js->min.y);
    *x = rx > 0.0f ? clamp1(((float)js->pos.x - cx) / rx) : 0.0f;
    *y = ry > 0.0f ? clamp1(((float)js->pos.y - cy) / ry) : 0.0f;   /* up is positive, as XNA's */
}

static void scan(void)
{
    g_gc_connected = PAD_ScanPads();
    WPAD_ScanPads();
    g_scanned_frame = g_frame;
}

void mgrt_plat_pad_state(int index, MgrtPadState *out)
{
    static const uint32_t gc[][2] = {
        { PAD_BUTTON_UP, XB_UP }, { PAD_BUTTON_DOWN, XB_DOWN }, { PAD_BUTTON_LEFT, XB_LEFT },
        { PAD_BUTTON_RIGHT, XB_RIGHT }, { PAD_BUTTON_START, XB_START }, { PAD_TRIGGER_Z, XB_RS },
        { PAD_BUTTON_A, XB_A }, { PAD_BUTTON_B, XB_B }, { PAD_BUTTON_X, XB_X }, { PAD_BUTTON_Y, XB_Y },
    };
    static const uint32_t sideways[][2] = {
        { WPAD_BUTTON_RIGHT, XB_UP }, { WPAD_BUTTON_LEFT, XB_DOWN }, { WPAD_BUTTON_UP, XB_LEFT },
        { WPAD_BUTTON_DOWN, XB_RIGHT }, { WPAD_BUTTON_PLUS, XB_START }, { WPAD_BUTTON_MINUS, XB_BACK },
        { WPAD_BUTTON_2, XB_A }, { WPAD_BUTTON_1, XB_B }, { WPAD_BUTTON_A, XB_X }, { WPAD_BUTTON_B, XB_Y },
    };
    static const uint32_t upright[][2] = {
        { WPAD_BUTTON_UP, XB_UP }, { WPAD_BUTTON_DOWN, XB_DOWN }, { WPAD_BUTTON_LEFT, XB_LEFT },
        { WPAD_BUTTON_RIGHT, XB_RIGHT }, { WPAD_BUTTON_PLUS, XB_START }, { WPAD_BUTTON_MINUS, XB_BACK },
        { WPAD_BUTTON_A, XB_A }, { WPAD_BUTTON_B, XB_B }, { WPAD_NUNCHUK_BUTTON_C, XB_X },
        { WPAD_NUNCHUK_BUTTON_Z, XB_Y },
    };
    static const uint32_t classic[][2] = {
        { WPAD_CLASSIC_BUTTON_UP, XB_UP }, { WPAD_CLASSIC_BUTTON_DOWN, XB_DOWN },
        { WPAD_CLASSIC_BUTTON_LEFT, XB_LEFT }, { WPAD_CLASSIC_BUTTON_RIGHT, XB_RIGHT },
        { WPAD_CLASSIC_BUTTON_PLUS, XB_START }, { WPAD_CLASSIC_BUTTON_MINUS, XB_BACK },
        { WPAD_CLASSIC_BUTTON_ZL, XB_LS }, { WPAD_CLASSIC_BUTTON_ZR, XB_RS },
        { WPAD_CLASSIC_BUTTON_A, XB_A }, { WPAD_CLASSIC_BUTTON_B, XB_B },
        { WPAD_CLASSIC_BUTTON_X, XB_X }, { WPAD_CLASSIC_BUTTON_Y, XB_Y },
    };
    u32            type;
    size_t         i;

    if (index < 0 || index > 3) return;
    if (g_scanned_frame != g_frame) scan();

    if ((g_gc_connected & (1u << index)) != 0) {
        const uint16_t held = PAD_ButtonsHeld(index);
        out->connected = true;
        for (i = 0; i < sizeof(gc) / sizeof(gc[0]); i++) {
            out->has |= gc[i][1];
            if (held & gc[i][0]) out->buttons |= gc[i][1];
        }
        /* a stick reaches about 100 of its 127 steps, a trigger about 200 of its 255 */
        out->left_x = clamp1((float)PAD_StickX(index) / 100.0f);
        out->left_y = clamp1((float)PAD_StickY(index) / 100.0f);
        out->right_x = clamp1((float)PAD_SubStickX(index) / 100.0f);
        out->right_y = clamp1((float)PAD_SubStickY(index) / 100.0f);
        out->left_trigger = (float)PAD_TriggerL(index) / 200.0f;
        out->right_trigger = (float)PAD_TriggerR(index) / 200.0f;
        if (out->left_trigger > 1.0f) out->left_trigger = 1.0f;
        if (out->right_trigger > 1.0f) out->right_trigger = 1.0f;
        out->has |= MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y | MGRT_HAS_RIGHT_X | MGRT_HAS_RIGHT_Y |
                    MGRT_HAS_LEFT_TRIGGER | MGRT_HAS_RIGHT_TRIGGER;
        out->vibration = true;
    }

    if (WPAD_Probe(index, &type) == WPAD_ERR_NONE) {
        const uint32_t held = WPAD_ButtonsHeld(index);
        const uint32_t (*map)[2] = sideways;
        size_t         count = sizeof(sideways) / sizeof(sideways[0]);
        expansion_t    exp;
        float          x = 0.0f, y = 0.0f;

        out->connected = true;
        out->vibration = true;
        if ((held & (WPAD_BUTTON_HOME | WPAD_CLASSIC_BUTTON_HOME)) != 0) g_quit = true;
        WPAD_Expansion(index, &exp);
        if (exp.type == WPAD_EXP_NUNCHUK) {
            map = upright;
            count = sizeof(upright) / sizeof(upright[0]);
            remote_stick(&exp.nunchuk.js, &x, &y);
            out->left_x = clamp1(out->left_x + x);
            out->left_y = clamp1(out->left_y + y);
            out->has |= MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y;
        } else if (exp.type == WPAD_EXP_CLASSIC) {
            map = classic;
            count = sizeof(classic) / sizeof(classic[0]);
            remote_stick(&exp.classic.ljs, &x, &y);
            out->left_x = clamp1(out->left_x + x);
            out->left_y = clamp1(out->left_y + y);
            remote_stick(&exp.classic.rjs, &x, &y);
            out->right_x = clamp1(out->right_x + x);
            out->right_y = clamp1(out->right_y + y);
            if (exp.classic.l_shoulder > out->left_trigger) out->left_trigger = exp.classic.l_shoulder;
            if (exp.classic.r_shoulder > out->right_trigger) out->right_trigger = exp.classic.r_shoulder;
            out->has |= MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y | MGRT_HAS_RIGHT_X | MGRT_HAS_RIGHT_Y |
                        MGRT_HAS_LEFT_TRIGGER | MGRT_HAS_RIGHT_TRIGGER;
        }
        for (i = 0; i < count; i++) {
            out->has |= map[i][1];
            if (held & map[i][0]) out->buttons |= map[i][1];
        }
    }
}

/* The motors only know on and off. */
bool mgrt_plat_pad_vibrate(int index, float left, float right)
{
    const bool on = left > 0.0f || right > 0.0f;
    if (index < 0 || index > 3) return false;
    PAD_ControlMotor(index, on ? PAD_MOTOR_RUMBLE : PAD_MOTOR_STOP);
    WPAD_Rumble(index, on ? 1 : 0);
    return true;
}

bool mgrt_plat_key_down(int xna_key)
{
    (void)xna_key;
    return false;
}

/* The mouse: where the first Wii Remote points (its last place while it points off the
 * screen), A the left button, B the right one. */
void mgrt_plat_mouse_state(MgrtMouseState *out)
{
    static float x, y;
    u32          type;
    WPADData    *data;
    if (g_scanned_frame != g_frame) scan();
    if (WPAD_Probe(WPAD_CHAN_0, &type) != WPAD_ERR_NONE) return;
    data = WPAD_Data(WPAD_CHAN_0);
    if (data == NULL) return;
    out->present = true;
    if (data->ir.valid) {
        x = data->ir.x;
        y = data->ir.y;
    }
    out->x = x;
    out->y = y;
    if (data->btns_h & WPAD_BUTTON_A) out->buttons |= 1u;
    if (data->btns_h & WPAD_BUTTON_B) out->buttons |= 2u;
}
void mgrt_plat_mouse_set(float x, float y) { (void)x; (void)y; }
void mgrt_plat_mouse_visible(bool visible) { (void)visible; }

/* After a frame: the pads are read again for the next one. */
void mgrt_plat_input_frame(void)
{
    g_frame++;
}

/* --- saves --------------------------------------------------------------------------------
 * The core's save block as save.bin in the game's folder on the SD card. */

static void save_path(char *out, size_t size)
{
    game_folder(out, size);
    strncat(out, "/save.bin", size - strlen(out) - 1);
}

bool mgrt_plat_save_load(void **data, uint32_t *size)
{
    char  path[256];
    FILE *f;
    long  n;
    save_path(path, sizeof(path));
    f = fopen(path, "rb");
    if (f == NULL) return false;
    fseek(f, 0, SEEK_END);
    n = ftell(f);
    fseek(f, 0, SEEK_SET);
    *data = n > 0 ? malloc((size_t)n) : NULL;
    if (*data == NULL || fread(*data, 1, (size_t)n, f) != (size_t)n) {
        free(*data);
        fclose(f);
        return false;
    }
    fclose(f);
    *size = (uint32_t)n;
    return true;
}

bool mgrt_plat_save_store(const void *data, uint32_t size)
{
    char  path[256];
    FILE *f;
    bool  ok;
    save_path(path, sizeof(path));
    f = fopen(path, "wb");
    if (f == NULL) return false;
    ok = fwrite(data, 1, size, f) == size;
    return fclose(f) == 0 && ok;
}
