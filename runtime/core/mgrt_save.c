/* Saved files of the game (File/FileStream writes, IsolatedStorageFile, XNA's
 * StorageContainer in framework/bcl and framework/xna): a set of named files in RAM, read from
 * the platform's save block when first used and written back to it whole after each change.
 *
 * Changes are written by mgrt_save_flush, once per frame (GraphicsDevice.Present) and at the
 * end of the program: a VMU write takes most of a second, and a game that saves several files
 * in one frame then writes once.
 *
 * Block format (little-endian): "MGRTSAV1", u32 count, then per file u16 name length, the
 * name (UTF-8, '/' separated as the game wrote it), u32 size, the bytes. Names compare without
 * regard to ASCII case and '\' and '/' (as on Windows, where XNA games were made). */
#include <stdlib.h>
#include <string.h>

#include <il2c.h>

#include "mgrt_core.h"
#include "mgrt_platform.h"

typedef struct {
    char    *name;
    uint8_t *data;
    uint32_t size;
} SaveFile;

static SaveFile *g_files;
static int       g_count, g_cap;
static bool      g_loaded, g_dirty;

static const char g_magic[8] = { 'M', 'G', 'R', 'T', 'S', 'A', 'V', '1' };

static uint32_t rd32(const uint8_t *p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }
static void     wr32(uint8_t *p, uint32_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); p[2] = (uint8_t)(v >> 16); p[3] = (uint8_t)(v >> 24); }

static bool add(const char *name, size_t name_len, const uint8_t *data, uint32_t size)
{
    SaveFile *f;
    if (g_count == g_cap) {
        const int cap = g_cap != 0 ? g_cap * 2 : 16;
        SaveFile *grown = (SaveFile *)realloc(g_files, sizeof(SaveFile) * (size_t)cap);
        if (grown == NULL) return false;
        g_files = grown;
        g_cap = cap;
    }
    f = &g_files[g_count];
    f->name = (char *)malloc(name_len + 1);
    f->data = (uint8_t *)malloc(size != 0 ? size : 1);
    if (f->name == NULL || f->data == NULL) { free(f->name); free(f->data); return false; }
    memcpy(f->name, name, name_len);
    f->name[name_len] = 0;
    if (size != 0) memcpy(f->data, data, size);
    f->size = size;
    g_count++;
    return true;
}

static void load(void)
{
    void    *blob;
    uint32_t size, count, i, at = 12;

    if (g_loaded) return;
    g_loaded = true;
    if (!mgrt_plat_save_load(&blob, &size)) return;
    if (size < 12 || memcmp(blob, g_magic, 8) != 0) {
        mgrt_plat_log("mgrt: the save data is not readable, starting without it\n");
        free(blob);
        return;
    }
    count = rd32((const uint8_t *)blob + 8);
    for (i = 0; i < count; i++) {
        const uint8_t *p = (const uint8_t *)blob;
        uint32_t       name_len, data_len;
        if (at + 2 > size) break;
        name_len = (uint32_t)p[at] | ((uint32_t)p[at + 1] << 8);
        if (at + 2 + name_len + 4 > size) break;
        data_len = rd32(p + at + 2 + name_len);
        if (at + 6 + name_len + data_len > size) break;
        add((const char *)p + at + 2, name_len, p + at + 6 + name_len, data_len);
        at += 6 + name_len + data_len;
    }
    free(blob);
}

static bool persist(void)
{
    uint32_t size = 12, at = 12;
    uint8_t *blob;
    int      i;
    bool     ok;

    for (i = 0; i < g_count; i++) size += 6 + (uint32_t)strlen(g_files[i].name) + g_files[i].size;
    blob = (uint8_t *)malloc(size);
    if (blob == NULL) return false;
    memcpy(blob, g_magic, 8);
    wr32(blob + 8, (uint32_t)g_count);
    for (i = 0; i < g_count; i++) {
        const uint32_t n = (uint32_t)strlen(g_files[i].name);
        blob[at] = (uint8_t)n;
        blob[at + 1] = (uint8_t)(n >> 8);
        memcpy(blob + at + 2, g_files[i].name, n);
        wr32(blob + at + 2 + n, g_files[i].size);
        memcpy(blob + at + 6 + n, g_files[i].data, g_files[i].size);
        at += 6 + n + g_files[i].size;
    }
    ok = mgrt_plat_save_store(blob, size);
    free(blob);
    if (!ok) mgrt_plat_log("mgrt: the save data could not be written\n");
    return ok;
}

/* The name as stored: '/' separators, no leading "./" or '/'. */
static void normalize(const wchar_t *name, char *out, int size)
{
    char  tmp[512];
    char *p = tmp, *o = out;
    mgrt_core_utf8(name, tmp, sizeof(tmp));
    for (char *c = tmp; *c; c++) if (*c == '\\') *c = '/';
    while (p[0] == '.' && p[1] == '/') p += 2;
    while (*p == '/') p++;
    while (*p && o < out + size - 1) *o++ = *p++;
    *o = 0;
}

static int same(const char *a, const char *b)
{
    for (; *a && *b; a++, b++) {
        char x = *a, y = *b;
        if (x >= 'A' && x <= 'Z') x = (char)(x - 'A' + 'a');
        if (y >= 'A' && y <= 'Z') y = (char)(y - 'A' + 'a');
        if (x != y) return 0;
    }
    return *a == *b;
}

static int find(const wchar_t *name)
{
    char n[512];
    int  i;
    load();
    normalize(name, n, sizeof(n));
    for (i = 0; i < g_count; i++) if (same(g_files[i].name, n)) return i;
    return -1;
}

/* Size of a saved file, -1 if there is none. */
int32_t mgrt_save_size(const wchar_t *name)
{
    const int i = find(name);
    return i >= 0 ? (int32_t)g_files[i].size : -1;
}

void mgrt_save_read(const wchar_t *name, System_Array *buffer)
{
    const int i = find(name);
    if (i < 0 || buffer == NULL || buffer->Length < (intptr_t)g_files[i].size) return;
    memcpy(il2c_array_item0ptr__(buffer), g_files[i].data, g_files[i].size);
}

/* Writes the changes since the last flush to the platform. */
void mgrt_save_flush(void)
{
    if (!g_dirty) return;
    g_dirty = false;
    persist();
}

/* Replaces (or creates) a file with `length` bytes of `data`; written at the next flush. */
int32_t mgrt_save_write(const wchar_t *name, System_Array *data, int32_t length)
{
    const int i = find(name);
    uint8_t  *copy;
    if (data == NULL || length < 0 || (intptr_t)length > data->Length) return -1;
    if (i >= 0) {
        copy = (uint8_t *)malloc(length != 0 ? (size_t)length : 1u);
        if (copy == NULL) return -1;
        memcpy(copy, il2c_array_item0ptr__(data), (size_t)length);
        free(g_files[i].data);
        g_files[i].data = copy;
        g_files[i].size = (uint32_t)length;
    } else {
        char n[512];
        normalize(name, n, sizeof(n));
        if (!add(n, strlen(n), (const uint8_t *)il2c_array_item0ptr__(data), (uint32_t)length)) return -1;
    }
    g_dirty = true;
    return 0;
}

int32_t mgrt_save_delete(const wchar_t *name)
{
    const int i = find(name);
    if (i < 0) return 0;
    free(g_files[i].name);
    free(g_files[i].data);
    g_files[i] = g_files[g_count - 1];
    g_count--;
    g_dirty = true;
    return 1;
}

int32_t mgrt_save_count(void)
{
    load();
    return g_count;
}

/* The UTF-8 name of file `index` into `buffer`; its length (-1: index or buffer). */
int32_t mgrt_save_name(int32_t index, System_Array *buffer)
{
    size_t n;
    load();
    if (index < 0 || index >= g_count || buffer == NULL) return -1;
    n = strlen(g_files[index].name);
    if ((intptr_t)n > buffer->Length) return -1;
    memcpy(il2c_array_item0ptr__(buffer), g_files[index].name, n);
    return (int32_t)n;
}
