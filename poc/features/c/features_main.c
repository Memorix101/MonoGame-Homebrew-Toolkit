/* Milestone 1 language feature checks: C side. */
#include <stdio.h>
#include <stdint.h>
#include <il2c.h>
#include <Features.h>

static const char* names[] = { "", "generics", "interfaces", "delegates", "static ctor",
    "enums/switch", "exceptions", "foreach/strings", "boxing", "double/Math", "instance delegate", "List<T>", "Dictionary<,>", "Func/Action", "BCL exceptions", "Random/format", "stack joins", "IEnumerable copy", "array interfaces", "LINQ", "Regex", "float format" };

void mgrt_check(int32_t id, int32_t ok)
{
    printf("check %2d %-18s %s\n", (int)id, (id > 0 && id <= 21) ? names[id] : "-", ok ? "ok" : "FAIL"); if (id == 25 || id == 61) printf("   value %d\n", (int)ok);
}

int main(int argc, char** argv)
{
    (void)argc; (void)argv;
    il2c_initialize();
    int32_t fails = Features_Program_Main();
    il2c_shutdown();
    printf("features: %d failed\n", (int)fails);
    return (int)fails;
}

