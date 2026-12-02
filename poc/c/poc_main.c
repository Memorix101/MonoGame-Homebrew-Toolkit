/* Milestone 1 proof of concept: C side of the P/Invoke calls and the entry point. */
#include <stdio.h>
#include <stdint.h>
#include <il2c.h>
#include <Poc.h>

#ifdef _arch_dreamcast
#include <kos.h>
#endif

/* Called from C# via [DllImport("__Internal")]. */
void mgrt_poc_print(int32_t tag, int32_t value)
{
    printf("poc: tag=%d value=%d\n", (int)tag, (int)value);
}

float mgrt_poc_scale(float value)
{
    return value * 2.5f;
}

int main(int argc, char** argv)
{
    (void)argc; (void)argv;
    il2c_initialize();
    int32_t result = Poc_Program_Main();
    il2c_shutdown();
    printf("poc: Main returned %d (%s)\n", (int)result, result == 0 ? "OK" : "FAIL");
    return (int)result;
}
