/* stb_vorbis (third_party/stb, fetched by `make stb`): decodes the songs the PSP and Wii bakers
 * keep as Ogg Vorbis (minutes of PCM would not fit into the consoles' memory). */
#if defined(__GNUC__)
#pragma GCC diagnostic ignored "-Wall"
#pragma GCC diagnostic ignored "-Wextra"
#endif
#define STB_VORBIS_NO_PUSHDATA_API
#define STB_VORBIS_NO_STDIO
#include "stb_vorbis.c"
