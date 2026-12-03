/* File access through C stdio, for platforms whose C library maps paths to their file systems
 * (the PC; KallistiOS: /rd, /cd, /pc). The data directory is MGRT_DATA_DIR, or on the PC the
 * environment variable MGRT_DATA. MGRT_PATH_BACKSLASH: paths with backslashes (the Xbox). */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "../core/mgrt_platform.h"

#ifndef MGRT_DATA_DIR
#define MGRT_DATA_DIR "data"
#endif

struct MgrtFile {
    FILE *f;
};

MgrtFile *mgrt_plat_open(const char *path)
{
    char        full[512];
    const char *dir = getenv("MGRT_DATA");
    MgrtFile     *file;
    FILE       *f;
    size_t      i;

    snprintf(full, sizeof(full), "%s/%s", dir != NULL ? dir : MGRT_DATA_DIR, path);
#ifdef MGRT_PATH_BACKSLASH
    for (i = 0; full[i] != 0; i++)
        if (full[i] == '/') full[i] = '\\';
#else
    for (i = 0; full[i] != 0; i++)
        if (full[i] == '\\') full[i] = '/';
#endif
    f = fopen(full, "rb");
    if (f == NULL) return NULL;
    file = malloc(sizeof(MgrtFile));
    if (file == NULL) { fclose(f); return NULL; }
    file->f = f;
    return file;
}

uint32_t mgrt_plat_read(MgrtFile *file, void *buffer, uint32_t size)
{
    return (uint32_t)fread(buffer, 1, size, file->f);
}

bool mgrt_plat_seek(MgrtFile *file, uint32_t offset)
{
    return fseek(file->f, (long)offset, SEEK_SET) == 0;
}

uint32_t mgrt_plat_size(MgrtFile *file)
{
    long keep = ftell(file->f), size;
    fseek(file->f, 0, SEEK_END);
    size = ftell(file->f);
    fseek(file->f, keep, SEEK_SET);
    return (uint32_t)size;
}

void mgrt_plat_close(MgrtFile *file)
{
    fclose(file->f);
    free(file);
}
