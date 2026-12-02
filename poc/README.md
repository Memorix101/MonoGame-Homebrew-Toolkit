# Milestone 1: proof of concept

`cs/Program.cs` has a struct with methods, a three-level class hierarchy with a virtual method,
an array of objects and two P/Invoke calls (`[DllImport("__Internal")]`) into `c/poc_main.c`.
Pipeline: Roslyn -> `mgrtlink` (links in the mini BCL `framework/bcl`, removes generics,
`tools/translator/mgrtlink`) -> vendored IL2C -> gcc / kos-cc.

`features/` checks more language features one by one (see below).

```
make -C poc                                   # PC: build and run the PoC
make -C poc APP=features                      # PC: language feature checks
source /opt/toolchains/dc/kos/environ.sh
make -C poc PLATFORM=dreamcast [APP=features] # Dreamcast ELF in poc/build/<app>/dreamcast/
make -C poc APP=features reference            # the same checks under real .NET
```

Run the ELF in the Windows build of Flycast or in Deecy; the Linux Flycast AppImage is not
reliable under WSL.

## Result (2026-12-01)

Identical output on PC (gcc, native) and Dreamcast (kos-cc, Flycast with serial console):

```
poc: tag=0 value=0
poc: tag=1 value=30
poc: tag=2 value=49
poc: tag=100 value=79
poc: tag=101 value=21
poc: tag=102 value=22
poc: Main returned 0 (OK)
```

Checked: Linux Flycast AppImage only (not reliable under WSL), not yet in the Windows Flycast, Deecy or on real hardware.

## Findings

- IL2C (devel, 2022) translates a `net8.0` assembly without problems; it maps
  `System.Private.CoreLib` to its own runtime headers.
- Upstream P/Invoke resolves functions with `dlopen`/`dlsym` at runtime. Patched to emit direct
  calls for `"__Internal"` (see `tools/translator/il2c/README.md`).
- Upstream has no bare-metal single-threaded platform; added `IL2C_RETRO`.
- Exceptions use setjmp/longjmp in the IL2C runtime; nothing to decide here yet.
- The Dreamcast ELF is 2.1 MB unstripped (whole IL2C runtime linked, `-O2`, no `--gc-sections`).
  Size has not been optimized yet.

## Language feature checks (`features/`)

| Feature | PC | Notes |
|---|---|---|
| interfaces (class and boxed struct, casts between them) | ok | after fixes 5 and 6 |
| delegates, closures, multicast events, instance delegates | ok | non-generic delegate types only |
| static constructors | ok | |
| enums, `[Flags]`, `switch` | ok | |
| exceptions: throw/catch/finally, own exception classes, catch via base class | ok | fixes 16, 17 |
| BCL exceptions (`KeyNotFoundException`, `ArgumentOutOfRangeException`, collection modified) | ok | mini BCL |
| `foreach` over arrays, string concat, `int.ToString`, `==` on strings | ok | |
| boxing, `is`, `Equals` | ok | |
| `double`, `System.Math` | ok | after fixes 4 and 7 |
| generics defined in the game (types, methods, `ref T`, `T[]`, generic base class) | ok | via mgrtlink, fix 9 |
| `List<T>` (add/insert/remove/RemoveAll/sort/foreach/Contains) | ok | mini BCL |
| `Dictionary<,>` (string and int keys, resize, remove, foreach) | ok | mini BCL |
| `Func<>`, `Action<>`, lambdas with captures | ok | mini BCL |

Fix numbers refer to `tools/translator/il2c/README.md`. `make -C poc APP=features reference`
runs the same checks under real .NET; all pass there too. The Dreamcast build of `features` was
only run in the Linux Flycast, which is unreliable (all checks printed `ok`, the final summary
line was missing); it still needs a run in the Windows Flycast or Deecy.

## Open for the next milestones

- Measure what translated code costs: generated code keeps an explicit GC frame per method
  (`il2c_link_execution_frame`), which matters for SpriteBatch-heavy inner loops.
- Strings across P/Invoke are passed as `wchar_t*` (UTF-16 on the managed side, 4-byte `wchar_t`
  with gcc); the XNA natives will want UTF-8 or explicit marshaling.
- Generics: decided to monomorphize on the IL level (`mgrtlink`) and keep IL2C as the C backend.
  IL2X was evaluated (2026-12-01) and rejected: its current code base is a restart that has no
  object creation, arrays, virtual dispatch or exceptions yet; the older version is abandoned
  since 2019.
- Mini BCL (`framework/bcl`): `List<T>`, `Dictionary<,>`, `KeyValuePair<,>`, `Func<>`/`Action<>`,
  `Predicate<>`, `Comparison<>`, `EqualityComparer<>`, `Comparer<>`, collection interfaces.
  Which further types are needed is decided by the API scanner (milestone 2).
- Exceptions keep only the message (no inner exception, no stack trace): the runtime's
  `System_Exception` has no fields for them.
- The game assemblies are compiled against .NET 8's BCL; IL2C maps it by name to its own small
  runtime. We need a defined BCL surface (our own reference assembly or a manifest check), see
  the API scanner milestone.
