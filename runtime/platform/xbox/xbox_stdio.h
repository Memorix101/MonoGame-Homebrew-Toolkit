/* Included before every source of an Xbox build (-include): what the runtime uses of the C
 * library and nxdk's does not have or leads nowhere (xbox_system.c has them).
 * - stdout leads nowhere, so what the runtime prints (Console.WriteLine, its own messages)
 *   goes to the platform layer's log instead: the serial port with MGRT_XBOX_LOG, log.txt with
 *   MGRT_XBOX_LOGFILE;
 * - clock_gettime (the Stopwatch's clock) and wcscasecmp;
 * - reading floating-point numbers, the wide integer conversions and snprintf's %e and %f are
 *   stubs or missing in nxdk, as is exp2f, and its pow keeps the result in a float:
 *   xbox_libc.c has them;
 * - the program's main is called by the platform layer's, which reports a crash (a CPU
 *   exception) to the log instead of leaving a black screen. */
#ifndef XBOX_STDIO_H
#define XBOX_STDIO_H

#include <stddef.h>
#include <time.h>

int mgrt_xbox_putchar(int c);
int mgrt_xbox_printf(const char *format, ...);

#define putchar mgrt_xbox_putchar
#define printf  mgrt_xbox_printf

#define CLOCK_MONOTONIC 1
int clock_gettime(int clock, struct timespec *ts);
int wcscasecmp(const wchar_t *a, const wchar_t *b);

#define snprintf mgrt_xbox_snprintf
#define strtod   mgrt_xbox_strtod
#define strtof   mgrt_xbox_strtof
#define wcstod   mgrt_xbox_wcstod
#define wcstof   mgrt_xbox_wcstof
#define wcstol   mgrt_xbox_wcstol
#define wcstoul  mgrt_xbox_wcstoul
#define wcstoll  mgrt_xbox_wcstoll
#define wcstoull mgrt_xbox_wcstoull
#define exp2f    mgrt_xbox_exp2f
#define pow      mgrt_xbox_pow

#define main mgrt_xbox_game_main

#endif
