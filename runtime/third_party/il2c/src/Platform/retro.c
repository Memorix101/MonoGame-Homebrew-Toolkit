// MonoGame Homebrew Toolkit: bare single-threaded platform (Dreamcast, PSP, Wii).

#include <il2c_private.h>

#if defined(IL2C_RETRO)

void il2c_initialize(void)
{
    il2c_initialize__();
}

void il2c_shutdown(void)
{
    il2c_shutdown__();
}

void il2c_sleep(uint32_t milliseconds)
{
    // Not used by the game loop; the platform layer owns frame timing.
    (void)milliseconds;
}

// MonoGame Homebrew Toolkit (fix 64): Console output as UTF-8 bytes (narrow stdio): non-ASCII
// text survives (it became '?' before), and stdout stays byte-oriented, so the runtime's own
// fputs logs are not dropped (a wide write had made glibc drop them).
static void il2c_write_utf8__(const wchar_t* s)
{
    for (; *s; s++) {
        uint32_t c = (uint32_t)*s;
        if (c >= 0xD800 && c <= 0xDBFF && s[1] >= 0xDC00 && s[1] <= 0xDFFF) {
            c = 0x10000u + ((c - 0xD800u) << 10) + ((uint32_t)s[1] - 0xDC00u);
            s++;
        }
        if (c < 0x80) putchar((int)c);
        else if (c < 0x800) { putchar((int)(0xC0 | (c >> 6))); putchar((int)(0x80 | (c & 0x3F))); }
        else if (c < 0x10000) { putchar((int)(0xE0 | (c >> 12))); putchar((int)(0x80 | ((c >> 6) & 0x3F))); putchar((int)(0x80 | (c & 0x3F))); }
        else { putchar((int)(0xF0 | (c >> 18))); putchar((int)(0x80 | ((c >> 12) & 0x3F))); putchar((int)(0x80 | ((c >> 6) & 0x3F))); putchar((int)(0x80 | (c & 0x3F))); }
    }
}

void il2c_write(const wchar_t* s)
{
    il2c_assert(s != NULL);
    il2c_write_utf8__(s);
}

void il2c_writeline(const wchar_t* s)
{
    il2c_write(s);
    putchar('\n');
    fflush(stdout); /* newlib buffers stdout fully when it is not a terminal */
}

bool il2c_readline(wchar_t* buffer, int32_t length)
{
    (void)buffer; (void)length;
    return false;
}

#endif
