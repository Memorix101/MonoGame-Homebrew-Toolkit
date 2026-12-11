# SDL2 platform layer (and the web)

`PLATFORM=sdl2` builds a game on SDL2 and OpenGL ES 2.0 for the host; `PLATFORM=web` builds
the same layer with Emscripten for the browser (see docs/building.md). Both read the PC's
package (`xnapipe --platform pc`: RGBA8 textures in their own size, 16-bit PCM sounds, Ogg
Vorbis songs) and report the PC's platform id.

The layer is meant as the base for whatever else SDL2 runs on with OpenGL ES 2.0 or better: such
a port needs its compiler, flags and libraries in the `Makefile` (`SDL2_CC`, `SDL2_CFLAGS`,
`SDL2_LIBS` are enough where the system is like the host) and, where it differs, a few lines
here, as the browser has under `__EMSCRIPTEN__`.

| File | What |
|---|---|
| `sdl2_system.c` | the window (the size of the game's back buffer, shrunk to fit the monitor; `MGRT_WINDOW=WxH`), time, output, events, the end of a frame (vertical sync and never more than 60 frames a second), the keyboard by scancodes, the mouse, up to four game controllers in SDL's Xbox layout with vibration, the screenshot of the tests (a PNG with stored pixels), saves (one file: `MGRT_SAVE`, or `save.bin` next to the data directory) |
| `sdl2_gl.c` | graphics: the context is OpenGL ES 3.0, else ES 2.0, else desktop OpenGL 2.1 (`MGRT_GL=es3`, `es2` or `gl` takes one only); two shaders in GLSL ES 1.00 (the quads; the vertices the core shades, with BasicEffect's pixel stage, the second texture, the cube environment map, the alpha test and fog, as in the PC layer); quads batched until the texture or a state changes; render targets as framebuffer objects with a depth buffer (their rows are bottom up: flipped when drawn and when read) |
| `sdl2_audio.c` | the shared mixer (`runtime/platform/mgrt_mixer.c`, songs through stb_vorbis) on an SDL audio device, 48 kHz stereo; `MGRT_NOAUDIO=1` turns it off |
| `web_pre.js` | the browser only (`emcc --pre-js`): the page's query string becomes the environment (`index.html?MGRT_PROFILE=1`), and for the tests the output and the screenshot are posted to `MGRT_UPLOAD` |

In the browser:

- the end of a frame waits for the browser's next one (`requestAnimationFrame`); the game's
  loop stays as it is, the build uses Asyncify to give way from inside it;
- the package is loaded into the virtual file system as `/data` before the program starts;
- saves are `/save/save.bin`, kept in the browser's IndexedDB (written before `save_store`
  returns);
- sound starts with the first key, click or button: browsers do not let a page play before.

Not there: the profile overlay (`MGRT_PROFILE` goes to the log; the layer has no font), and
hardware T&L (`mgrt_gfx_draw_3d_direct`: the core shades). With OpenGL ES 2.0 itself (no 3.0,
no desktop OpenGL) a texture whose sides are not powers of two does not repeat, and a render
target's depth buffer has 16 bits. OpenGL ES 3.0 and WebGL 2 filter across the edges of a cube
map, which MonoGame does not.
