/* Saves on the Dreamcast: one file on the first VMU (memory card) found, with the VMS header
 * the BIOS file manager shows (MGRT_GAME_NAME, a plain icon; KallistiOS' fs_vmu adds it when
 * writing and strips it when reading). The file name is the game's name in capitals, at most
 * 12 characters, as VMU file names are. Writing replaces the file whole. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <kos.h>
#include <dc/maple.h>
#include <dc/vmu_pkg.h>
#include <dc/fs_vmu.h>

#include "../../core/mgrt_platform.h"

#ifndef MGRT_GAME_NAME
#define MGRT_GAME_NAME "MGRT"
#endif

static bool vmu_path(char *out, size_t size)
{
    char             name[13];
    int              i, n = 0;
    static bool      waited;
    maple_device_t  *dev = maple_enum_type(0, MAPLE_FUNC_MEMCARD);

    /* Right after boot the maple bus may not have found the VMU yet: wait up to a second,
     * once (a game usually reads its saves at start). */
    for (i = 0; dev == NULL && !waited && i < 50; i++) {
        thd_sleep(20);
        dev = maple_enum_type(0, MAPLE_FUNC_MEMCARD);
    }
    waited = true;
    if (dev == NULL) return false;
    for (i = 0; MGRT_GAME_NAME[i] != 0 && n < 12; i++) {
        char c = MGRT_GAME_NAME[i];
        if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_') name[n++] = c;
    }
    if (n == 0) { memcpy(name, "MGRT", 4); n = 4; }
    name[n] = 0;
    snprintf(out, size, "/vmu/%c%d/%s", 'a' + dev->port, dev->unit, name);
    return true;
}

bool mgrt_plat_save_load(void **data, uint32_t *size)
{
    char       path[64];
    file_t     f;
    ssize_t    n;
    uint8_t   *raw;
    vmu_pkg_t  pkg;
    void      *copy;

    if (!vmu_path(path, sizeof(path))) return false;
    f = fs_open(path, O_RDONLY);   /* the payload: fs_vmu strips the VMS header */
    if (f < 0) return false;
    n = (ssize_t)fs_total(f);
    raw = (uint8_t *)malloc(n > 0 ? (size_t)n : 1u);
    if (raw == NULL || n <= 0 || fs_read(f, raw, (size_t)n) != n) {
        free(raw);
        fs_close(f);
        return false;
    }
    fs_close(f);
    (void)pkg;
    (void)copy;
    *data = raw;   /* may end with padding to whole blocks: the core's format has a count */
    *size = (uint32_t)n;
    return true;
}

bool mgrt_plat_save_store(const void *data, uint32_t size)
{
    static uint8_t icon[512];
    char           path[64];
    vmu_pkg_t      pkg;
    int            i;
    file_t         f;
    bool           ok;

    memset(&pkg, 0, sizeof(pkg));
    strncpy(pkg.desc_short, MGRT_GAME_NAME, sizeof(pkg.desc_short) - 1);
    strncpy(pkg.desc_long, "Saved game (MonoGame Retro Toolkit)", sizeof(pkg.desc_long) - 1);
    strncpy(pkg.app_id, "MGRT", sizeof(pkg.app_id) - 1);
    /* a 32x32 icon, 4 bits per pixel: a frame of colour 1 on colour 0 */
    for (i = 0; i < 32 * 32; i++) {
        const int x = i % 32, y = i / 32;
        const int c = (x < 2 || x > 29 || y < 2 || y > 29 || (y > 13 && y < 18)) ? 1 : 0;
        if (i & 1) icon[i / 2] = (uint8_t)((icon[i / 2] & 0xF0) | c);
        else icon[i / 2] = (uint8_t)((icon[i / 2] & 0x0F) | (c << 4));
    }
    pkg.icon_cnt = 1;
    pkg.icon_anim_speed = 0;
    pkg.icon_pal[0] = 0xF248;   /* ARGB4444 */
    pkg.icon_pal[1] = 0xFFFF;
    pkg.icon_data = icon;
    pkg.eyecatch_type = VMUPKG_EC_NONE;
    if (!vmu_path(path, sizeof(path))) return false;
    f = fs_open(path, O_WRONLY | O_TRUNC | O_CREAT);
    if (f < 0) return false;
    {
        const int     hdr = fs_vmu_set_header(f, &pkg);   /* fs_vmu writes it in front of the data */
        const ssize_t written = fs_write(f, data, size);
        const int     closed = fs_close(f);
        ok = hdr == 0 && written == (ssize_t)size && closed == 0;
        if (!ok) printf("mgrt: VMU save %s: header %d, written %d of %u, close %d\n", path, hdr, (int)written, (unsigned)size, closed);
    }
#ifdef MGRT_DC_FBLOG
    {   /* debugging: what the VMU's directory holds now */
        char           dir[16];
        file_t         d;
        dirent_t      *e;
        memcpy(dir, path, 8);
        dir[8] = 0;
        d = fs_open(dir, O_RDONLY | O_DIR);
        if (d >= 0) {
            printf("VMU %s:", dir);
            while ((e = fs_readdir(d)) != NULL) printf(" %s(%d)", e->name, e->size);
            printf("\n");
            fs_close(d);
        }
    }
#endif
    return ok;
}
