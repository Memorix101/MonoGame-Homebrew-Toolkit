/* Dreamcast platform layer on KallistiOS: start-up, time, input and debug output
 * (adapted from the Godot Retro Runtime's dc_system.c). The graphics are in dc_pvr.c.
 *
 * Leaving the program: KallistiOS' default A+B+X+Y+START. */
#include <stdio.h>
#include <wchar.h>
#include <string.h>

#include <kos.h>
#include <assert.h>

#include "../../core/mgrt_platform.h"
#include "dc_gfx.h"

KOS_INIT_FLAGS(INIT_DEFAULT);

uint8_t mgrt_plat_id(void)
{
    return MGRT_PLATFORM_DREAMCAST;
}

#ifdef MGRT_DC_FBLOG
static void fblog_exception(irq_t code, irq_context_t *context, void *data)
{
    (void)data;
    printf("\n\n*** exception %04x at PC %08lx (PR %08lx)\n", (unsigned)code,
           (unsigned long)context->pc, (unsigned long)context->pr);
    for (;;) {}
}

static void fblog_assert(const char *file, int line, const char *expr, const char *msg, const char *func)
{
    printf("\n\n*** assert %s:%d %s: %s %s\n", file, line, func ? func : "", expr ? expr : "", msg ? msg : "");
    for (;;) {}
}
#endif

void mgrt_plat_boot(void)
{
#ifdef MGRT_DC_FBLOG
    /* debugging: printf into the frame buffer (visible when the game stops before a frame),
     * and CPU exceptions as one short line (KOS' own report scrolls off the screen) */
    dbgio_dev_select("fb");
    irq_set_handler(EXC_DATA_ADDRESS_READ, fblog_exception, NULL);
    irq_set_handler(EXC_DATA_ADDRESS_WRITE, fblog_exception, NULL);
    irq_set_handler(EXC_ILLEGAL_INSTR, fblog_exception, NULL);
    irq_set_handler(EXC_SLOT_ILLEGAL_INSTR, fblog_exception, NULL);
    irq_set_handler(EXC_GENERAL_FPU, fblog_exception, NULL);
    irq_set_handler(EXC_FPU, fblog_exception, NULL);
    irq_set_handler(EXC_UNHANDLED_EXC, fblog_exception, NULL);
    assert_set_handler(fblog_assert);
#endif
}

bool mgrt_plat_init(const char *title, int width, int height)
{
    (void)title;
    (void)width; /* the screen is 640 x 480; the core scales the back buffer */
    (void)height;
    if (!dc_gfx_init()) return false;
    dc_audio_init();
    return true;
}

void mgrt_plat_shutdown(void)
{
    dc_audio_shutdown();
    dc_gfx_shutdown();
}

bool mgrt_plat_should_quit(void)
{
    return false;
}

uint64_t mgrt_plat_time_us(void)
{
    return timer_us_gettime64();
}

void mgrt_plat_log(const char *text)
{
    /* dbgio: the serial port, or dc-tool's console. Console.WriteLine (IL2C) may have made
     * stdout wide-oriented, which drops narrow output */
    if (fwide(stdout, 0) > 0) fwprintf(stdout, L"%s", text);
    else fputs(text, stdout);
    fflush(stdout);
}

bool mgrt_plat_screenshot(const char *path)
{
    (void)path;
    return false;
}

/* --- input --------------------------------------------------------------------------- */

/* XNA Buttons bits (MonoGame 3.5 values). The Dreamcast pad has no Back, shoulder buttons
 * or stick clicks; its analog triggers are reported as triggers. */
static const struct { uint32_t cont; uint32_t xna; } g_buttons[] = {
    { CONT_DPAD_UP, 1 }, { CONT_DPAD_DOWN, 2 }, { CONT_DPAD_LEFT, 4 }, { CONT_DPAD_RIGHT, 8 },
    { CONT_START, 16 }, { CONT_A, 4096 }, { CONT_B, 8192 }, { CONT_X, 16384 }, { CONT_Y, 32768 },
};

/* The controller's capabilities (KOS' cont_has_capabilities) as XNA Buttons bits. */
static const struct { uint32_t cap; uint32_t xna; } g_caps[] = {
    { CONT_CAPABILITY_DPAD_UP, 1 }, { CONT_CAPABILITY_DPAD_DOWN, 2 }, { CONT_CAPABILITY_DPAD_LEFT, 4 },
    { CONT_CAPABILITY_DPAD_RIGHT, 8 }, { CONT_CAPABILITY_START, 16 }, { CONT_CAPABILITY_A, 4096 },
    { CONT_CAPABILITY_B, 8192 }, { CONT_CAPABILITY_X, 16384 }, { CONT_CAPABILITY_Y, 32768 },
    { CONT_CAPABILITY_ANALOG_X, MGRT_HAS_LEFT_X }, { CONT_CAPABILITY_ANALOG_Y, MGRT_HAS_LEFT_Y },
    { CONT_CAPABILITY_ANALOG2_X, MGRT_HAS_RIGHT_X }, { CONT_CAPABILITY_ANALOG2_Y, MGRT_HAS_RIGHT_Y },
    { CONT_CAPABILITY_LTRIG, MGRT_HAS_LEFT_TRIGGER }, { CONT_CAPABILITY_RTRIG, MGRT_HAS_RIGHT_TRIGGER },
};

/* The rumble pack in an expansion slot of the controller's port. */
static maple_device_t *rumble_pack(const maple_device_t *cont)
{
    int u;
    for (u = 1; u < MAPLE_UNIT_COUNT; u++) {
        maple_device_t *dev = maple_enum_dev(cont->port, u);
        if (dev != NULL && (dev->info.functions & MAPLE_FUNC_PURUPURU) != 0) return dev;
    }
    return NULL;
}

static float axis(int value)
{
    const float v = (float)value * (1.0f / 127.0f);
    return v < -1.0f ? -1.0f : (v > 1.0f ? 1.0f : v);
}

void mgrt_plat_pad_state(int index, MgrtPadState *out)
{
    maple_device_t *dev = maple_enum_type(index, MAPLE_FUNC_CONTROLLER);
    cont_state_t   *state = dev != NULL ? (cont_state_t *)maple_dev_status(dev) : NULL;
    size_t          i;

    if (state == NULL) {
        return;
    }
    out->connected = true;
    for (i = 0; i < sizeof(g_buttons) / sizeof(g_buttons[0]); i++) {
        if (state->buttons & g_buttons[i].cont) {
            out->buttons |= g_buttons[i].xna;
        }
    }
    for (i = 0; i < sizeof(g_caps) / sizeof(g_caps[0]); i++) {
        if (cont_has_capabilities(dev, g_caps[i].cap) == 1) {
            out->has |= g_caps[i].xna;
        }
    }
    out->vibration = rumble_pack(dev) != NULL;
    out->left_x = axis(state->joyx);
    out->left_y = -axis(state->joyy);   /* XNA: up is positive */
    if (out->has & MGRT_HAS_RIGHT_X) {  /* twin-stick pads */
        out->right_x = axis(state->joy2x);
        out->right_y = -axis(state->joy2y);
    }
    out->left_trigger = (float)state->ltrig * (1.0f / 255.0f);
    out->right_trigger = (float)state->rtrig * (1.0f / 255.0f);
}

/* SetVibration on the rumble pack (one motor). The stronger of the two motors sets the
 * power (1..7); the left (low frequency) motor lowers the frequency, the right raises it.
 * Sent only when it changes; continuous until the next change. */
static uint32_t g_rumble[4] = { 0, 0, 0, 0 };

bool mgrt_plat_pad_vibrate(int index, float left, float right)
{
    maple_device_t   *dev = maple_enum_type(index, MAPLE_FUNC_CONTROLLER);
    maple_device_t   *pack = dev != NULL ? rumble_pack(dev) : NULL;
    purupuru_effect_t effect = { .raw = 0 };
    const float       power = left > right ? left : right;

    if (pack == NULL) return false;
    effect.motor = 1;
    if (power > 0.0f) {
        int fpow = (int)(power * 7.0f + 0.5f);
        effect.cont = true;
        effect.fpow = (uint32_t)(fpow < 1 ? 1 : fpow);
        /* 10 Hz for the left motor alone .. 50 Hz for the right alone */
        effect.freq = (uint8_t)(10.0f + 40.0f * right / (left + right));
    }
    if (effect.raw == g_rumble[index & 3]) return true;
    if (purupuru_rumble(pack, &effect) != MAPLE_EOK) return false;
    g_rumble[index & 3] = effect.raw;
    return true;
}

/* The Dreamcast keyboard: USB HID usage codes (KOS' kbd_key_t) to XNA Keys (Windows virtual
 * key codes). Letters and digits are computed. */
static const uint8_t g_hid_keys[][2] = {
    { KBD_KEY_ENTER, 13 }, { KBD_KEY_ESCAPE, 27 }, { KBD_KEY_BACKSPACE, 8 }, { KBD_KEY_TAB, 9 },
    { KBD_KEY_SPACE, 32 }, { KBD_KEY_MINUS, 189 }, { KBD_KEY_PLUS, 187 }, { KBD_KEY_LBRACKET, 219 },
    { KBD_KEY_RBRACKET, 221 }, { KBD_KEY_BACKSLASH, 220 }, { KBD_KEY_SEMICOLON, 186 },
    { KBD_KEY_QUOTE, 222 }, { KBD_KEY_TILDE, 192 }, { KBD_KEY_COMMA, 188 }, { KBD_KEY_PERIOD, 190 },
    { KBD_KEY_SLASH, 191 }, { KBD_KEY_CAPSLOCK, 20 }, { KBD_KEY_PRINT, 44 }, { KBD_KEY_SCRLOCK, 145 },
    { KBD_KEY_PAUSE, 19 }, { KBD_KEY_INSERT, 45 }, { KBD_KEY_HOME, 36 }, { KBD_KEY_PGUP, 33 },
    { KBD_KEY_DEL, 46 }, { KBD_KEY_END, 35 }, { KBD_KEY_PGDOWN, 34 }, { KBD_KEY_RIGHT, 39 },
    { KBD_KEY_LEFT, 37 }, { KBD_KEY_DOWN, 40 }, { KBD_KEY_UP, 38 }, { KBD_KEY_PAD_NUMLOCK, 144 },
    { KBD_KEY_PAD_DIVIDE, 111 }, { KBD_KEY_PAD_MULTIPLY, 106 }, { KBD_KEY_PAD_MINUS, 109 },
    { KBD_KEY_PAD_PLUS, 107 }, { KBD_KEY_PAD_ENTER, 13 }, { KBD_KEY_PAD_0, 96 },
    { KBD_KEY_PAD_PERIOD, 110 },
};

static uint32_t g_keys[8];   /* XNA Keys held, read in mgrt_plat_input_frame */

static void key_set(int xna)
{
    g_keys[(xna >> 5) & 7] |= 1u << (xna & 31);
}

static void read_keyboard(void)
{
    maple_device_t *dev = maple_enum_type(0, MAPLE_FUNC_KEYBOARD);
    kbd_state_t    *state = dev != NULL ? (kbd_state_t *)maple_dev_status(dev) : NULL;
    int             k;
    size_t          i;

    memset(g_keys, 0, sizeof(g_keys));
    if (state == NULL) return;
    for (k = KBD_KEY_A; k <= KBD_KEY_Z; k++)
        if (state->key_states[k].is_down) key_set('A' + (k - KBD_KEY_A));
    for (k = KBD_KEY_1; k <= KBD_KEY_9; k++)
        if (state->key_states[k].is_down) key_set('1' + (k - KBD_KEY_1));
    if (state->key_states[KBD_KEY_0].is_down) key_set('0');
    for (k = KBD_KEY_F1; k <= KBD_KEY_F12; k++)
        if (state->key_states[k].is_down) key_set(112 + (k - KBD_KEY_F1));
    for (k = KBD_KEY_PAD_1; k <= KBD_KEY_PAD_9; k++)
        if (state->key_states[k].is_down) key_set(97 + (k - KBD_KEY_PAD_1));
    for (i = 0; i < sizeof(g_hid_keys) / sizeof(g_hid_keys[0]); i++)
        if (state->key_states[g_hid_keys[i][0]].is_down) key_set(g_hid_keys[i][1]);
    /* modifiers: LeftShift 160, RightShift 161, LeftControl 162, RightControl 163,
     * LeftAlt 164, RightAlt 165; S1/S2 as LeftWindows 91 / RightWindows 92 */
    if (state->cond.modifiers.lctrl) key_set(162);
    if (state->cond.modifiers.lshift) key_set(160);
    if (state->cond.modifiers.lalt) key_set(164);
    if (state->cond.modifiers.s1) key_set(91);
    if (state->cond.modifiers.rctrl) key_set(163);
    if (state->cond.modifiers.rshift) key_set(161);
    if (state->cond.modifiers.ralt) key_set(165);
    if (state->cond.modifiers.s2) key_set(92);
}

bool mgrt_plat_key_down(int xna_key)
{
    return xna_key >= 0 && xna_key < 256 && (g_keys[xna_key >> 5] & (1u << (xna_key & 31))) != 0;
}

/* The Dreamcast mouse reports movement: the position is summed in screen pixels (640x480),
 * starting in the middle and kept on the screen; dz is the wheel. KOS overwrites the deltas at
 * each maple poll (60 Hz) and they are read once a frame, so below 60 fps movement is lost. */
static float   g_mouse_x = 320.0f, g_mouse_y = 240.0f;
static int32_t g_wheel;
static bool    g_mouse_present;
static uint32_t g_mouse_buttons;

static void read_mouse(void)
{
    maple_device_t *dev = maple_enum_type(0, MAPLE_FUNC_MOUSE);
    mouse_state_t  *state = dev != NULL ? (mouse_state_t *)maple_dev_status(dev) : NULL;

    g_mouse_present = state != NULL;
    g_mouse_buttons = 0;
    if (state == NULL) return;
    g_mouse_x += (float)state->dx;
    g_mouse_y += (float)state->dy;
    if (g_mouse_x < 0.0f) g_mouse_x = 0.0f;
    if (g_mouse_x > 639.0f) g_mouse_x = 639.0f;
    if (g_mouse_y < 0.0f) g_mouse_y = 0.0f;
    if (g_mouse_y > 479.0f) g_mouse_y = 479.0f;
    g_wheel -= state->dz * 120;   /* the sign is not checked on a real mouse yet */
    g_mouse_buttons = ((state->buttons & MOUSE_LEFTBUTTON) ? 1u : 0u) |
                      ((state->buttons & MOUSE_RIGHTBUTTON) ? 2u : 0u) |
                      ((state->buttons & MOUSE_SIDEBUTTON) ? 4u : 0u);
}

void mgrt_plat_mouse_state(MgrtMouseState *out)
{
    out->present = g_mouse_present;
    out->x = g_mouse_x;
    out->y = g_mouse_y;
    out->buttons = g_mouse_buttons;
    out->wheel = g_wheel;
    out->hwheel = 0;
}

void mgrt_plat_mouse_set(float x, float y)
{
    g_mouse_x = x;
    g_mouse_y = y;
}

/* There is no cursor: a game that wants one draws it. */
void mgrt_plat_mouse_visible(bool visible)
{
    (void)visible;
}

void mgrt_plat_input_frame(void)
{
    read_keyboard();
    read_mouse();
}

/* The screen is 640x480 whatever the back buffer: the core's scaling layer adapts. */
void mgrt_plat_resize(int width, int height)
{
    (void)width; (void)height;
}
