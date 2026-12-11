/* Between the files of the SDL2 layer. */
#ifndef SDL2_GFX_H
#define SDL2_GFX_H

#include <stdbool.h>
#include <stdint.h>

#include <SDL.h>

/* sdl2_gl.c */
bool        sdl2_gfx_init(const char *title, int width, int height);
void        sdl2_gfx_shutdown(void);
SDL_Window *sdl2_gfx_window(void);
void        sdl2_gfx_resized(void);   /* the window has a new size */
/* The frame being drawn as RGBA, top row first (malloc'd), for the screenshot. */
uint8_t    *sdl2_gfx_read_screen(int *width, int *height);

/* sdl2_system.c: shows the frame, waits for the next one, reads the events. */
void sdl2_frame_end(void);

/* sdl2_audio.c */
void sdl2_audio_init(void);
void sdl2_audio_shutdown(void);

#endif
