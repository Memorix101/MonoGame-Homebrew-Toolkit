/* PSP platform layer on the PSP SDK (pspdev): start-up, time, debug output, input and saves
 * (adapted from the Godot Retro Runtime's psp_system.c). The graphics are in psp_gu.c, the
 * sound in psp_audio.c.
 *
 * Leaving the program: the HOME button, through the system's own question. Saves: the
 * system's saved data (see below).
 * The current directory is the game's folder on the memory stick (EBOOT.PBP, data/). */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <pspctrl.h>
#include <pspdisplay.h>
#include <pspkernel.h>
#include <psppower.h>
#include <psputility.h>

#include "../../core/mgrt_platform.h"
#include "psp_gfx.h"

PSP_MODULE_INFO("MonoGameHomebrewToolkit", 0, 1, 0);
PSP_MAIN_THREAD_ATTR(PSP_THREAD_ATTR_USER | PSP_THREAD_ATTR_VFPU);
PSP_MAIN_THREAD_STACK_SIZE_KB(512);
/* Everything but 2 MB, which stay for the stacks of the threads and the system's own needs. */
PSP_HEAP_SIZE_KB(-2048);

uint8_t mgrt_plat_id(void)
{
    return MGRT_PLATFORM_PSP;
}

/* --- leaving --------------------------------------------------------------------------- */

static volatile bool g_quit;

static int exit_callback(int arg1, int arg2, void *common)
{
    (void)arg1; (void)arg2; (void)common;
    g_quit = true;
    return 0;
}

static int callback_thread(SceSize args, void *argp)
{
    (void)args; (void)argp;
    int cb = sceKernelCreateCallback("exit", exit_callback, NULL);
    sceKernelRegisterExitCallback(cb);
    sceKernelSleepThreadCB();
    return 0;
}

/* --- start, time, output ----------------------------------------------------------------- */


void mgrt_plat_boot(void)
{
    int thread = sceKernelCreateThread("callbacks", callback_thread, 0x11, 0xFA0, 0, NULL);
    if (thread >= 0) sceKernelStartThread(thread, 0, NULL);
    scePowerSetClockFrequency(333, 333, 166);   /* the full speed of the CPU */
#ifdef MGRT_PSP_LOGFILE
    freopen("log.txt", "w", stdout);   /* the console output and the runtime's log */
#endif
}

static char g_title[0x80] = "MonoGame Homebrew Toolkit";

bool mgrt_plat_init(const char *title, int width, int height)
{
    (void)width; (void)height;
    if (title != NULL && title[0] != 0) snprintf(g_title, sizeof(g_title), "%s", title);
    sceCtrlSetSamplingCycle(0);
    sceCtrlSetSamplingMode(PSP_CTRL_MODE_ANALOG);
    if (!psp_gfx_init()) return false;
    psp_audio_init();
    return true;
}

void mgrt_plat_shutdown(void)
{
    psp_audio_shutdown();
    psp_gfx_shutdown();
    fflush(stdout);
    sceKernelExitGame();
}

bool mgrt_plat_should_quit(void)
{
    return g_quit;
}

uint64_t mgrt_plat_time_us(void)
{
    return (uint64_t)sceKernelGetSystemTimeWide();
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

/* The screen is 480 x 272 whatever the back buffer: the core's scaling layer adapts. */
void mgrt_plat_resize(int width, int height)
{
    (void)width; (void)height;
}

/* --- input ----------------------------------------------------------------------------- */

/* XNA Buttons bits: the PSP's face buttons as the Xbox pad's (Cross A, Circle B, Square X,
 * Triangle Y), Select is Back, L and R the shoulders. */
static const struct { uint32_t psp; uint32_t xna; } g_buttons[] = {
    { PSP_CTRL_UP, 1 }, { PSP_CTRL_DOWN, 2 }, { PSP_CTRL_LEFT, 4 }, { PSP_CTRL_RIGHT, 8 },
    { PSP_CTRL_START, 16 }, { PSP_CTRL_SELECT, 32 }, { PSP_CTRL_LTRIGGER, 256 }, { PSP_CTRL_RTRIGGER, 512 },
    { PSP_CTRL_CROSS, 4096 }, { PSP_CTRL_CIRCLE, 8192 }, { PSP_CTRL_SQUARE, 16384 }, { PSP_CTRL_TRIANGLE, 32768 },
};

static float stick(unsigned char v)
{
    float f = ((float)v - 128.0f) / 127.0f;
    return f < -1.0f ? -1.0f : (f > 1.0f ? 1.0f : f);
}

void mgrt_plat_pad_state(int index, MgrtPadState *out)
{
    SceCtrlData pad;
    size_t      i;
    if (index != 0) return;   /* one pad: the PSP itself */
    if (sceCtrlPeekBufferPositive(&pad, 1) <= 0) return;
    out->connected = true;
    for (i = 0; i < sizeof(g_buttons) / sizeof(g_buttons[0]); i++) {
        out->has |= g_buttons[i].xna;
        if (pad.Buttons & g_buttons[i].psp) out->buttons |= g_buttons[i].xna;
    }
    out->has |= MGRT_HAS_LEFT_X | MGRT_HAS_LEFT_Y;
    out->left_x = stick(pad.Lx);
    out->left_y = -stick(pad.Ly);   /* XNA: up is positive */
}

bool mgrt_plat_pad_vibrate(int index, float left, float right)
{
    (void)index; (void)left; (void)right;
    return false;
}

bool mgrt_plat_key_down(int xna_key)
{
    (void)xna_key;
    return false;
}

void mgrt_plat_mouse_state(MgrtMouseState *out) { (void)out; }
void mgrt_plat_mouse_set(float x, float y) { (void)x; (void)y; }
void mgrt_plat_mouse_visible(bool visible) { (void)visible; }
void mgrt_plat_input_frame(void) { }

/* --- saves -------------------------------------------------------------------------------
 * The core's save block as the system's saved data (sceUtilitySavedata, automatic load and
 * save without the system's dialog): ms0:/PSP/SAVEDATA/<game name>SAVE0/DATA.BIN, listed in
 * the XMB with the game's title. The game name is "MGRT" and five digits from the title, so
 * each game has its own. Waiting for the utility blocks (it runs on its own threads); a save
 * happens at most once a frame, when a file changed. When the utility fails the block goes to
 * save.bin in the game's folder (where the first version kept it; it is still read when there
 * is no saved data yet). */

#define SAVE_BUF_MAX (1024u * 1024u)

static void save_params(SceUtilitySavedataParam *p, int mode, void *buf, SceSize buf_size, SceSize size)
{
    uint32_t    hash = 2166136261u;
    const char *c;
    memset(p, 0, sizeof(*p));
    p->base.size = sizeof(*p);
    sceUtilityGetSystemParamInt(PSP_SYSTEMPARAM_ID_INT_LANGUAGE, &p->base.language);
    sceUtilityGetSystemParamInt(PSP_SYSTEMPARAM_ID_INT_UNKNOWN, &p->base.buttonSwap);
    p->base.graphicsThread = 0x11;
    p->base.accessThread = 0x13;
    p->base.fontThread = 0x12;
    p->base.soundThread = 0x10;
    p->mode = (PspUtilitySavedataMode)mode;
    p->overwrite = 1;
    for (c = g_title; *c != 0; c++) hash = (hash ^ (uint8_t)*c) * 16777619u;
    snprintf(p->gameName, sizeof(p->gameName), "MGRT%05u", (unsigned)(hash % 100000u));
    snprintf(p->saveName, sizeof(p->saveName), "SAVE0");
    snprintf(p->fileName, sizeof(p->fileName), "DATA.BIN");
    p->dataBuf = buf;
    p->dataBufSize = buf_size;
    p->dataSize = size;
    snprintf(p->sfoParam.title, sizeof(p->sfoParam.title), "%s", g_title);
    snprintf(p->sfoParam.savedataTitle, sizeof(p->sfoParam.savedataTitle), "Saved data");
    snprintf(p->sfoParam.detail, sizeof(p->sfoParam.detail), "Made with the MonoGame Homebrew Toolkit");
    p->sfoParam.parentalLevel = 1;
    p->focus = PSP_UTILITY_SAVEDATA_FOCUS_LATEST;
}

/* Runs the utility to its end; its result (0 = done). */
static int run_savedata(SceUtilitySavedataParam *p)
{
    int r = sceUtilitySavedataInitStart(p);
    if (r < 0) return r;
    for (;;) {
        const int status = sceUtilitySavedataGetStatus();
        if (status == PSP_UTILITY_DIALOG_VISIBLE || status == PSP_UTILITY_DIALOG_INIT) sceUtilitySavedataUpdate(1);
        else if (status == PSP_UTILITY_DIALOG_QUIT) sceUtilitySavedataShutdownStart();
        else if (status == PSP_UTILITY_DIALOG_NONE || status < 0) break;
        sceDisplayWaitVblankStart();
    }
    return p->base.result;
}

static bool file_load(void **data, uint32_t *size)
{
    FILE *f = fopen("save.bin", "rb");
    long  n;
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

static bool file_store(const void *data, uint32_t size)
{
    FILE *f = fopen("save.bin", "wb");
    bool  ok;
    if (f == NULL) return false;
    ok = fwrite(data, 1, size, f) == size;
    return fclose(f) == 0 && ok;
}

bool mgrt_plat_save_load(void **data, uint32_t *size)
{
    SceUtilitySavedataParam p;
    void                   *buf = malloc(SAVE_BUF_MAX);
    int                     r;
    if (buf == NULL) return file_load(data, size);
    save_params(&p, PSP_UTILITY_SAVEDATA_AUTOLOAD, buf, SAVE_BUF_MAX, 0);
    r = run_savedata(&p);
    if (r == 0 && p.dataSize > 0) {
        *data = realloc(buf, p.dataSize);
        if (*data == NULL) *data = buf;
        *size = p.dataSize;
        return true;
    }
    free(buf);
    if (r != 0 && (uint32_t)r != 0x80110307u && (uint32_t)r != 0x80110327u) {   /* not "no saved data" */
        char text[80];
        snprintf(text, sizeof(text), "mgrt: loading the saved data failed (%08x)\n", (unsigned)r);
        mgrt_plat_log(text);
    }
    return file_load(data, size);
}

bool mgrt_plat_save_store(const void *data, uint32_t size)
{
    SceUtilitySavedataParam p;
    int                     r;
    if (size > SAVE_BUF_MAX) return false;
    save_params(&p, PSP_UTILITY_SAVEDATA_AUTOSAVE, (void *)data, size, size);
    r = run_savedata(&p);
    if (r == 0) return true;
    {
        char text[80];
        snprintf(text, sizeof(text), "mgrt: saving failed (%08x), writing save.bin\n", (unsigned)r);
        mgrt_plat_log(text);
    }
    return file_store(data, size);
}
