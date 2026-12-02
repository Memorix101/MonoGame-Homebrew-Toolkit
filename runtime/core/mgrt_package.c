/* Reader of the content package (docs/package-format.md): the header, the asset table and the
 * string table are read once; each asset when it is loaded. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "mgrt_package.h"
#include "mgrt_platform.h"

#define MGRT_PACKAGE_VERSION 1

typedef struct {
    uint32_t name;
    uint8_t  type;
    uint8_t  pad[3];
    uint32_t offset;
    uint32_t size;
} Asset;

static MgrtFile  *g_file;
static Asset   *g_assets;
static uint32_t g_asset_count;
static char    *g_strings;
static uint32_t g_strings_size;

static void log_error(const char *what)
{
    char text[160];
    snprintf(text, sizeof(text), "mgrt: content package: %s\n", what);
    mgrt_plat_log(text);
}

bool mgrt_package_open(void)
{
    uint8_t  head[32];
    uint32_t table_offset, strings_offset;
    const uint16_t one = 1;
    const bool big_endian = *(const uint8_t *)&one == 0;

    if (g_file != NULL) return true;
    g_file = mgrt_plat_open("content.xpk");
    if (g_file == NULL) {
        static bool said;   /* a game without content asks again at every file access */
        if (!said) log_error("content.xpk not found");
        said = true;
        return false;
    }
    if (mgrt_plat_read(g_file, head, sizeof(head)) != sizeof(head) || memcmp(head, "XPKG", 4) != 0) {
        log_error("not a package");
        return false;
    }
    if (head[4] != mgrt_plat_id() || head[5] != (big_endian ? 1 : 0)) {
        log_error("baked for another platform or byte order");
        return false;
    }
    if (*(uint16_t *)(head + 6) != MGRT_PACKAGE_VERSION) {
        log_error("wrong version; bake it again");
        return false;
    }
    table_offset = *(uint32_t *)(head + 12);
    g_asset_count = *(uint32_t *)(head + 16);
    strings_offset = *(uint32_t *)(head + 20);
    g_strings_size = *(uint32_t *)(head + 24);

    g_assets = malloc(g_asset_count * sizeof(Asset) + 1);
    g_strings = malloc(g_strings_size + 1);
    if (g_assets == NULL || g_strings == NULL ||
        !mgrt_plat_seek(g_file, table_offset) ||
        mgrt_plat_read(g_file, g_assets, g_asset_count * sizeof(Asset)) != g_asset_count * sizeof(Asset) ||
        !mgrt_plat_seek(g_file, strings_offset) ||
        mgrt_plat_read(g_file, g_strings, g_strings_size) != g_strings_size) {
        log_error("cannot read the tables");
        return false;
    }
    g_strings[g_strings_size] = 0;
    return true;
}

static int lower(int c)
{
    if (c == '\\') return '/';
    return (c >= 'A' && c <= 'Z') ? c + 32 : c;
}

int32_t mgrt_package_find(const char *name)
{
    uint32_t i;

    if (!mgrt_package_open()) return -1;
    for (i = 0; i < g_asset_count; i++) {
        const char *a = g_assets[i].name < g_strings_size ? g_strings + g_assets[i].name : "";
        const char *b = name;
        while (*a != 0 && lower(*a) == lower(*b)) { a++; b++; }
        if (*a == 0 && *b == 0) return (int32_t)i;
    }
    return -1;
}

/* Whether an asset's name starts with `prefix` + '/' (Directory.Exists). */
bool mgrt_package_has_directory(const char *prefix)
{
    uint32_t i;

    if (!mgrt_package_open()) return false;
    for (i = 0; i < g_asset_count; i++) {
        const char *a = g_assets[i].name < g_strings_size ? g_strings + g_assets[i].name : "";
        const char *b = prefix;
        while (*b != 0 && lower(*a) == lower(*b)) { a++; b++; }
        if (*b == 0 && (*a == '/' || *a == '\\')) return true;
    }
    return false;
}

uint8_t mgrt_package_type(int32_t index)
{
    return (index >= 0 && (uint32_t)index < g_asset_count) ? g_assets[index].type : 0;
}

uint32_t mgrt_package_size(int32_t index)
{
    return (index >= 0 && (uint32_t)index < g_asset_count) ? g_assets[index].size : 0u;
}

bool mgrt_package_read_into(int32_t index, void *buffer, uint32_t size)
{
    const Asset *a;

    if (index < 0 || (uint32_t)index >= g_asset_count) return false;
    a = &g_assets[index];
    if (size < a->size) return false;
    if (!mgrt_plat_seek(g_file, a->offset) || mgrt_plat_read(g_file, buffer, a->size) != a->size) {
        log_error("cannot read an asset");
        return false;
    }
    return true;
}

void *mgrt_package_read_range(int32_t index, uint32_t offset, uint32_t size)
{
    const Asset *a;
    void        *block;

    if (index < 0 || (uint32_t)index >= g_asset_count) return NULL;
    a = &g_assets[index];
    if (offset > a->size || size > a->size - offset) return NULL;
    block = malloc(size + 4);
    if (block == NULL || !mgrt_plat_seek(g_file, a->offset + offset) || mgrt_plat_read(g_file, block, size) != size) {
        free(block);
        log_error("cannot read an asset");
        return NULL;
    }
    return block;
}

void *mgrt_package_read(int32_t index, uint32_t *size)
{
    const Asset *a;
    void        *block;

    if (index < 0 || (uint32_t)index >= g_asset_count) return NULL;
    a = &g_assets[index];
    block = malloc(a->size + 4);   /* malloc is at least 8-byte aligned */
    if (block == NULL || !mgrt_plat_seek(g_file, a->offset) || mgrt_plat_read(g_file, block, a->size) != a->size) {
        free(block);
        log_error("cannot read an asset");
        return NULL;
    }
    if (size != NULL) *size = a->size;
    return block;
}
