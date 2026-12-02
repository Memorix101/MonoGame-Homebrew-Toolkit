/* Reader of the content package (docs/package-format.md). */
#ifndef MGRT_PACKAGE_H
#define MGRT_PACKAGE_H

#include <stdbool.h>
#include <stdint.h>

#define MGRT_ASSET_TEXTURE 1
#define MGRT_ASSET_FONT    2
#define MGRT_ASSET_SOUND   3
#define MGRT_ASSET_SONG    4
#define MGRT_ASSET_RAW     5

/* Opens the package of the game (content.xpk in the data directory). */
bool mgrt_package_open(void);
/* Index of an asset by name (case does not matter, '\' counts as '/'), or -1. */
int32_t mgrt_package_find(const char *name);
uint8_t mgrt_package_type(int32_t index);
bool mgrt_package_has_directory(const char *prefix);
/* Reads an asset into a malloc'ed, 4-byte aligned block; free it with free(). */
void *mgrt_package_read(int32_t index, uint32_t *size);
/* Size of an asset in bytes (0 if there is none), and reading it into a buffer of that size. */
uint32_t mgrt_package_size(int32_t index);
bool mgrt_package_read_into(int32_t index, void *buffer, uint32_t size);
/* Reads `size` bytes at `offset` inside an asset into a malloc'ed block (free() it). */
void *mgrt_package_read_range(int32_t index, uint32_t offset, uint32_t size);

#endif
