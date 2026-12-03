/* Xbox platform layer on nxdk: start-up, time, debug output, input and saves. The graphics are
 * in xbox_gl.c, the sound in xbox_audio.c.
 *
 * Files: D: is the folder default.xbe was started from (a disc, or a folder on the hard disk);
 * the package is in D:\data. Leaving the program returns to the dashboard.
 *
 * Output: nxdk's stdout leads nowhere, so printf and putchar are this file's (xbox_stdio.h,
 * included before every source). MGRT_XBOX_LOG (XBOX_DEFS) sends the text to the first serial
 * port of the console's Super I/O chip (xemu: -device lpc47m157 -serial ...), MGRT_XBOX_LOGFILE
 * into D:\log.txt (a game started from the hard disk). */
#include <excpt.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <SDL.h>
#include <hal/xbox.h>
#include <nxdk/mount.h>
#include <windows.h>
#include <xboxkrnl/xboxkrnl.h>

#include "../../core/mgrt_platform.h"
#include "xbox_gfx.h"

#ifndef MGRT_GAME_NAME
#define MGRT_GAME_NAME "mgrt"
#endif

uint8_t mgrt_plat_id(void)
{
    return MGRT_PLATFORM_XBOX;
}

/* --- output ----------------------------------------------------------------------------------- */

#ifdef MGRT_XBOX_LOG
static void out8(uint16_t port, uint8_t value)
{
    __asm__ volatile("outb %b0, %w1" : : "a"(value), "d"(port));
}

static uint8_t in8(uint16_t port)
{
    uint8_t value;
    __asm__ volatile("inb %w1, %b0" : "=a"(value) : "d"(port));
    return value;
}

/* The Super I/O chip (LPC47M157) is configured through ports 0x2E/0x2F: its first serial
 * port (logical device 4) at 0x3F8, switched on. */
static void serial_init(void)
{
    out8(0x2E, 0x55);
    out8(0x2E, 0x07); out8(0x2F, 0x04);
    out8(0x2E, 0x60); out8(0x2F, 0x03);
    out8(0x2E, 0x61); out8(0x2F, 0xF8);
    out8(0x2E, 0x30); out8(0x2F, 0x01);
    out8(0x2E, 0xAA);
}

static void serial_put(char c)
{
    int tries;
    for (tries = 0; tries < 100000 && (in8(0x3FD) & 0x20) == 0; tries++) { }
    out8(0x3F8, (uint8_t)c);
}
#endif

#ifdef MGRT_XBOX_LOGFILE
#undef putchar
#undef printf
/* Written through the kernel and flushed line by line: what was logged is on the disk when
 * the game hangs and the console is switched off. */
static HANDLE g_logfile = INVALID_HANDLE_VALUE;

static void logfile_close(void)
{
    if (g_logfile != INVALID_HANDLE_VALUE) CloseHandle(g_logfile);
    g_logfile = INVALID_HANDLE_VALUE;
}
#endif

static void log_bytes(const char *text, size_t n)
{
#ifdef MGRT_XBOX_LOG
    size_t i;
    for (i = 0; i < n; i++) serial_put(text[i]);
#endif
#ifdef MGRT_XBOX_LOGFILE
    if (g_logfile != INVALID_HANDLE_VALUE) {
        DWORD           written;
        IO_STATUS_BLOCK status;
        WriteFile(g_logfile, text, (DWORD)n, &written, NULL);
        if (memchr(text, '\n', n) != NULL) NtFlushBuffersFile(g_logfile, &status);
    }
#endif
    (void)text; (void)n;
}

int mgrt_xbox_putchar(int c)
{
    const char b = (char)c;
    log_bytes(&b, 1);
    return c;
}

int mgrt_xbox_printf(const char *format, ...)
{
    char    text[1024];
    va_list args;
    int     n;
    va_start(args, format);
    n = vsnprintf(text, sizeof(text), format, args);
    va_end(args);
    if (n > 0) log_bytes(text, (size_t)n < sizeof(text) ? (size_t)n : sizeof(text) - 1);
    return n;
}

void mgrt_plat_log(const char *text)
{
    log_bytes(text, strlen(text));
}

/* --- main ---------------------------------------------------------------------------------------
 * The program's main (renamed by xbox_stdio.h) inside an exception handler: a crash is written
 * to the log with the address of the instruction and the return addresses up the stack (to be
 * looked up in the link map, build/xbox/<game>/<game>.map), then the console returns to the
 * dashboard. */
#undef main
int mgrt_xbox_game_main(int argc, char **argv);

static int crash_report(EXCEPTION_POINTERS *info)
{
    const EXCEPTION_RECORD *r = info->ExceptionRecord;
    const CONTEXT          *c = info->ContextRecord;
    const uint32_t         *frame = (const uint32_t *)c->Ebp;
    const uint32_t          low = (uint32_t)c->Esp;
    int                     i;
    mgrt_xbox_printf("mgrt: crash %08x at %08x", (unsigned)r->ExceptionCode, (unsigned)c->Eip);
    if (r->NumberParameters >= 2) mgrt_xbox_printf(" (%s %08x)", r->ExceptionInformation[0] ? "write" : "read",
                                                   (unsigned)r->ExceptionInformation[1]);
    mgrt_xbox_printf("\nmgrt: called from");
    for (i = 0; i < 12 && (uint32_t)frame >= low && (uint32_t)frame < low + 0x100000u && ((uint32_t)frame & 3u) == 0; i++) {
        mgrt_xbox_printf(" %08x", (unsigned)frame[1]);
        if (frame[0] <= (uint32_t)frame) break;
        frame = (const uint32_t *)frame[0];
    }
    mgrt_xbox_printf("\n");
    return EXCEPTION_EXECUTE_HANDLER;
}

int main(void)
{
    static char *argv[] = { (char *)"default.xbe", NULL };
    __try {
        return mgrt_xbox_game_main(1, argv);
    } __except (crash_report(GetExceptionInformation())) {
#ifdef MGRT_XBOX_LOGFILE
        logfile_close();
#endif
    }
    return 1;
}

/* --- start, time ------------------------------------------------------------------------------ */

void mgrt_plat_boot(void)
{
#ifdef MGRT_XBOX_LOG
    serial_init();
#endif
#ifdef MGRT_XBOX_LOGFILE
    g_logfile = CreateFileA("D:\\log.txt", GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
#endif
}

bool mgrt_plat_init(const char *title, int width, int height)
{
    (void)title; (void)width; (void)height;
    if (!xbox_gfx_init()) return false;
    if (SDL_Init(SDL_INIT_GAMECONTROLLER) != 0) mgrt_plat_log("mgrt: no game controllers\n");
    xbox_audio_init();
    return true;
}

void mgrt_plat_shutdown(void)
{
    xbox_audio_shutdown();
    xbox_gfx_shutdown();
#ifdef MGRT_XBOX_LOGFILE
    logfile_close();
#endif
    exit(0);   /* back to the dashboard */
}

bool mgrt_plat_should_quit(void)
{
    return false;
}

uint64_t mgrt_plat_time_us(void)
{
    static uint64_t frequency;
    if (frequency == 0) frequency = KeQueryPerformanceFrequency();
    {
        const uint64_t ticks = KeQueryPerformanceCounter();
        return ticks / frequency * 1000000u + ticks % frequency * 1000000u / frequency;
    }
}

/* For the runtime's own clock and string compare (xbox_stdio.h). */
int clock_gettime(int clock, struct timespec *ts)
{
    const uint64_t us = mgrt_plat_time_us();
    (void)clock;
    ts->tv_sec = (time_t)(us / 1000000u);
    ts->tv_nsec = (long)(us % 1000000u) * 1000;
    return 0;
}

int wcscasecmp(const wchar_t *a, const wchar_t *b)
{
    for (;; a++, b++) {
        const wchar_t x = *a >= L'A' && *a <= L'Z' ? (wchar_t)(*a + 32) : *a;
        const wchar_t y = *b >= L'A' && *b <= L'Z' ? (wchar_t)(*b + 32) : *b;
        if (x != y) return x < y ? -1 : 1;
        if (x == 0) return 0;
    }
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
 * Pad i is the i-th controller SDL found (nxdk's SDL reads the pads over USB), in XNA's Buttons
 * bits. The Xbox controller by its names: A, B, X, Y, Start, Back, the stick clicks; White
 * and Black are the left and right shoulder, the triggers the triggers. */

static SDL_GameController *g_pads[4];
static uint32_t            g_scanned_frame = 0xFFFFFFFFu, g_frame;

static void scan(void)
{
    int i, n;
    SDL_GameControllerUpdate();
    for (i = 0; i < 4; i++)
        if (g_pads[i] != NULL && !SDL_GameControllerGetAttached(g_pads[i])) {
            SDL_GameControllerClose(g_pads[i]);
            g_pads[i] = NULL;
        }
    n = SDL_NumJoysticks();
    for (i = 0; i < n; i++) {
        const SDL_JoystickID id = SDL_JoystickGetDeviceInstanceID(i);
        int                  k, free_slot = -1;
        bool                 open = false;
        if (!SDL_IsGameController(i)) continue;
        for (k = 0; k < 4; k++) {
            if (g_pads[k] == NULL) { if (free_slot < 0) free_slot = k; continue; }
            if (SDL_JoystickInstanceID(SDL_GameControllerGetJoystick(g_pads[k])) == id) open = true;
        }
        if (!open && free_slot >= 0) g_pads[free_slot] = SDL_GameControllerOpen(i);
    }
    g_scanned_frame = g_frame;
}

static float axis(SDL_GameController *pad, SDL_GameControllerAxis a)
{
    const float v = (float)SDL_GameControllerGetAxis(pad, a) / 32767.0f;
    return v < -1.0f ? -1.0f : (v > 1.0f ? 1.0f : v);
}

void mgrt_plat_pad_state(int index, MgrtPadState *out)
{
    static const struct { SDL_GameControllerButton sdl; uint32_t xna; } map[] = {
        { SDL_CONTROLLER_BUTTON_DPAD_UP, 0x0001u }, { SDL_CONTROLLER_BUTTON_DPAD_DOWN, 0x0002u },
        { SDL_CONTROLLER_BUTTON_DPAD_LEFT, 0x0004u }, { SDL_CONTROLLER_BUTTON_DPAD_RIGHT, 0x0008u },
        { SDL_CONTROLLER_BUTTON_START, 0x0010u }, { SDL_CONTROLLER_BUTTON_BACK, 0x0020u },
        { SDL_CONTROLLER_BUTTON_LEFTSTICK, 0x0040u }, { SDL_CONTROLLER_BUTTON_RIGHTSTICK, 0x0080u },
        { SDL_CONTROLLER_BUTTON_LEFTSHOULDER, 0x0100u }, { SDL_CONTROLLER_BUTTON_RIGHTSHOULDER, 0x0200u },
        { SDL_CONTROLLER_BUTTON_A, 0x1000u }, { SDL_CONTROLLER_BUTTON_B, 0x2000u },
        { SDL_CONTROLLER_BUTTON_X, 0x4000u }, { SDL_CONTROLLER_BUTTON_Y, 0x8000u },
    };
    SDL_GameController *pad;
    size_t              i;
    if (index < 0 || index > 3) return;
    if (g_scanned_frame != g_frame) scan();
    pad = g_pads[index];
    if (pad == NULL) return;
    out->connected = true;
    for (i = 0; i < sizeof(map) / sizeof(map[0]); i++) {
        out->has |= map[i].xna;
        if (SDL_GameControllerGetButton(pad, map[i].sdl)) out->buttons |= map[i].xna;
    }
    out->left_x = axis(pad, SDL_CONTROLLER_AXIS_LEFTX);
    out->left_y = -axis(pad, SDL_CONTROLLER_AXIS_LEFTY);   /* up is positive, as XNA's */
    out->right_x = axis(pad, SDL_CONTROLLER_AXIS_RIGHTX);
    out->right_y = -axis(pad, SDL_CONTROLLER_AXIS_RIGHTY);
    out->left_trigger = axis(pad, SDL_CONTROLLER_AXIS_TRIGGERLEFT);
    out->right_trigger = axis(pad, SDL_CONTROLLER_AXIS_TRIGGERRIGHT);
    if (out->left_trigger < 0.0f) out->left_trigger = 0.0f;
    if (out->right_trigger < 0.0f) out->right_trigger = 0.0f;
    out->has |= MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y | MGRT_HAS_RIGHT_X | MGRT_HAS_RIGHT_Y | MGRT_HAS_LEFT_TRIGGER |
                MGRT_HAS_RIGHT_TRIGGER;
    out->vibration = true;
}

bool mgrt_plat_pad_vibrate(int index, float left, float right)
{
    if (index < 0 || index > 3 || g_pads[index] == NULL) return false;
    if (left < 0.0f) left = 0.0f;
    if (left > 1.0f) left = 1.0f;
    if (right < 0.0f) right = 0.0f;
    if (right > 1.0f) right = 1.0f;
    /* until the next call: SDL wants an end, an hour is none a game reaches */
    return SDL_GameControllerRumble(g_pads[index], (Uint16)(left * 65535.0f), (Uint16)(right * 65535.0f), 3600000u) == 0;
}

bool mgrt_plat_key_down(int xna_key)
{
    (void)xna_key;
    return false;
}

void mgrt_plat_mouse_state(MgrtMouseState *out) { (void)out; }
void mgrt_plat_mouse_set(float x, float y) { (void)x; (void)y; }
void mgrt_plat_mouse_visible(bool visible) { (void)visible; }

/* After a frame: the pads are read again for the next one. */
void mgrt_plat_input_frame(void)
{
    g_frame++;
}

/* --- saves --------------------------------------------------------------------------------
 * The core's save block as save.bin where the console keeps saved games: on the hard disk in
 * E:\UDATA\<title>\<save>\, with the two files the dashboard reads the names from
 * (TitleMeta.xbx, SaveMeta.xbx). Every XBE cxbe makes has the same title id, so the folder's
 * name is made from the game's instead (eight hex digits, as a title id would be). */

static void save_folder(char *title, size_t title_size, char *save, size_t save_size)
{
    uint32_t    hash = 2166136261u;
    const char *p;
    for (p = MGRT_GAME_NAME; *p != 0; p++) hash = (hash ^ (uint8_t)*p) * 16777619u;
    snprintf(title, title_size, "E:\\UDATA\\%08x", (unsigned)hash);
    snprintf(save, save_size, "%s\\000000000001", title);
}

/* "Key=value" as the dashboard reads it: UTF-16, little-endian, with a byte order mark. */
static void write_meta(const char *path, const char *key, const char *value)
{
    FILE *f = fopen(path, "wb");
    char  line[128];
    int   i, n;
    if (f == NULL) return;
    n = snprintf(line, sizeof(line), "%s=%s\r\n", key, value);
    fputc(0xFF, f);
    fputc(0xFE, f);
    for (i = 0; i < n; i++) { fputc(line[i], f); fputc(0, f); }
    fclose(f);
}

static bool mount_e(void)
{
    return nxIsDriveMounted('E') || nxMountDrive('E', "\\Device\\Harddisk0\\Partition1\\");
}

bool mgrt_plat_save_load(void **data, uint32_t *size)
{
    char  title[64], save[96], path[128];
    FILE *f;
    long  n;
    if (!mount_e()) return false;
    save_folder(title, sizeof(title), save, sizeof(save));
    snprintf(path, sizeof(path), "%s\\save.bin", save);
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
    char  title[64], save[96], path[128];
    FILE *f;
    bool  ok;
    if (!mount_e()) return false;
    save_folder(title, sizeof(title), save, sizeof(save));
    CreateDirectoryA("E:\\UDATA", NULL);
    if (CreateDirectoryA(title, NULL)) {
        snprintf(path, sizeof(path), "%s\\TitleMeta.xbx", title);
        write_meta(path, "TitleName", MGRT_GAME_NAME);
    }
    if (CreateDirectoryA(save, NULL)) {
        snprintf(path, sizeof(path), "%s\\SaveMeta.xbx", save);
        write_meta(path, "Name", MGRT_GAME_NAME);
    }
    snprintf(path, sizeof(path), "%s\\save.bin", save);
    f = fopen(path, "wb");
    if (f == NULL) return false;
    ok = fwrite(data, 1, size, f) == size;
    return fclose(f) == 0 && ok;
}
