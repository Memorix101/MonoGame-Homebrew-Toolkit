/* Shared state of the runtime core (not for the platform layers). */
#ifndef MGRT_CORE_H
#define MGRT_CORE_H

#include <stdbool.h>
#include <stdint.h>
#include <wchar.h>

/* Begins the platform frame if it is not open yet (the first Clear or draw of a frame). */
void mgrt_core_open_frame(void);

/* The game's back buffer and how it maps to the screen (the scaling layer). */
void mgrt_core_back_buffer(int width, int height);
void mgrt_core_back_buffer_size(int *width, int *height);
void mgrt_core_to_screen(float x, float y, float *sx, float *sy);
/* The back buffer's rectangle on the screen (for platforms that keep the bars around it black). */
void mgrt_core_screen_rect(int *x0, int *y0, int *x1, int *y1);
/* GraphicsDevice.Viewport (back buffer pixels); SpriteBatch draws relative to it. */
void mgrt_core_get_viewport(int *x, int *y, int *width, int *height);
/* The render target's size, or the back buffer's; the scissor rectangle when enabled. */
void mgrt_core_target_size(int *width, int *height);
bool mgrt_core_get_scissor(int *x, int *y, int *width, int *height);
/* Sets the platform clip to the viewport (and scissor) of the current target (mgrt_graphics.c). */
void mgrt_core_apply_clip(void);

/* The target's byte order. A game's byte[] data is little-endian as on .NET (PCM samples, the
 * content package's raw files); its uint and Color values are native, so a Color array is
 * R, G, B, A in memory on little-endian targets and A, B, G, R on big-endian ones (Wii). */
#if defined(__BYTE_ORDER__) && __BYTE_ORDER__ == __ORDER_BIG_ENDIAN__
#define MGRT_BIG_ENDIAN 1
#else
#define MGRT_BIG_ENDIAN 0
#endif

/* Reverses the bytes of each of `count` 32-bit words (in place, any alignment). */
static inline void mgrt_swap32s(uint8_t *p, uint32_t count)
{
    uint32_t i;
    for (i = 0; i < count; i++, p += 4) {
        uint8_t t = p[0]; p[0] = p[3]; p[3] = t;
        t = p[1]; p[1] = p[2]; p[2] = t;
    }
}

/* IL2C passes strings as wchar_t*; converts to UTF-8 (ASCII is enough for asset names). */
void mgrt_core_utf8(const wchar_t *text, char *out, int size);

/* mgrt_save.c: writes changed saved files to the platform */
void mgrt_save_flush(void);

/* Profiling (MGRT_PROFILE=1 in the environment, or built with -DMGRT_PROFILE): times per
 * frame of the core's parts, shown by the platform as an overlay (mgrt_gfx_overlay). */
/* X1, X2: sub-steps of shade and submit, shown as x1/x2 when used */
enum { MGRT_PROF_SHADE, MGRT_PROF_SUBMIT, MGRT_PROF_GC, MGRT_PROF_WAIT, MGRT_PROF_X1, MGRT_PROF_X2, MGRT_PROF_SLOTS };
extern bool g_mgrt_profile;
void mgrt_profile_add(int slot, uint64_t us);
void mgrt_profile_count(uint32_t vertices, uint32_t primitives);

#endif
