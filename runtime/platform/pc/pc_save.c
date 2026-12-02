/* Saves on the PC: one file, MGRT_SAVE if set, else save.bin next to the data directory
 * (build/pc/<game>/save.bin). Written to a temporary file and renamed, so a crash while
 * saving leaves the previous saves. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "../../core/mgrt_platform.h"

static void save_path(char *out, size_t size)
{
    const char *path = getenv("MGRT_SAVE");
    const char *data = getenv("MGRT_DATA");
    if (path != NULL) { snprintf(out, size, "%s", path); return; }
    snprintf(out, size, "%s/../save.bin", data != NULL ? data : "data");
}

bool mgrt_plat_save_load(void **data, uint32_t *size)
{
    char  path[512];
    FILE *f;
    long  n;
    void *block;

    save_path(path, sizeof(path));
    f = fopen(path, "rb");
    if (f == NULL) return false;
    fseek(f, 0, SEEK_END);
    n = ftell(f);
    fseek(f, 0, SEEK_SET);
    block = malloc(n > 0 ? (size_t)n : 1u);
    if (block == NULL || (n > 0 && fread(block, 1, (size_t)n, f) != (size_t)n)) {
        free(block);
        fclose(f);
        return false;
    }
    fclose(f);
    *data = block;
    *size = (uint32_t)n;
    return true;
}

bool mgrt_plat_save_store(const void *data, uint32_t size)
{
    char  path[512], tmp[520];
    FILE *f;
    bool  ok;

    save_path(path, sizeof(path));
    snprintf(tmp, sizeof(tmp), "%s.tmp", path);
    f = fopen(tmp, "wb");
    if (f == NULL) return false;
    ok = fwrite(data, 1, size, f) == size;
    ok = fclose(f) == 0 && ok;
    if (ok) ok = rename(tmp, path) == 0;
    if (!ok) remove(tmp);
    return ok;
}
