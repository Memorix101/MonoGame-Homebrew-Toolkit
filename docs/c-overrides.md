# Hand-optimized C (overrides)

IL2C's C is correct but plain. It copies every value through stack variables, it has no idea of
the hardware, and a hot loop in game or framework code stays as slow as the IL it came from.
An override replaces one generated C function with C written by hand, before the game is
compiled. The C# source stays unchanged, and so do the games in `games/`.

Typical candidates are math the game calls per object and per frame (matrix and vector
operations, collision tests), inner loops of the game's own update code, and framework code
on the 3D path. On the Dreamcast that code can use the SH4's vector unit through
[sh4zam](https://github.com/gyrovorbis/sh4zam).

## How it works

<p align="center">
  <img src="/docs/images/il2c_coverride_step.svg" width="75%"> 
</p>


- **Where overrides live:** `overrides/<game>/<name>.c` applies to one game.
  `overrides/all/<name>.c` applies to every game that has the function, which suits framework
  code such as `Matrix` or `Vector3`. A game without the function skips it silently: dead-code
  removal can drop the function, or a game may never use it. If both directories override the
  same function, the game's version wins.
- **What an override can see:** It is compiled in the same translation unit as the generated
  code. Every generated type, header and static helper is visible without includes. The
  generated version stays callable as `<name>__mgrt_generated`, for a fallback or for
  comparison.
- **Platforms:** The generated C is the same for every platform, and so is an override.
  Guard Dreamcast-only code with `#ifdef _arch_dreamcast`. For math, call sh4zam on both
  platforms (see its rules below).

## Workflow

```sh
make game GAME=spacepatrol                         # generate the C once
make override-find GAME=spacepatrol FUNC=Matrix_op # list the generated names that match
make override-new  GAME=spacepatrol FUNC=Microsoft_Xna_Framework_Matrix_op_Multiply__Microsoft_Xna_Framework_Matrix_Microsoft_Xna_Framework_Matrix
#   -> overrides/spacepatrol/<name>.c            the function, to edit
#      overrides/spacepatrol/<name>.generated.c  what IL2C generated, for reference
make override-new GAME=spacepatrol OVERRIDE_DIR=overrides/all FUNC=...   # for every game
make run GAME=spacepatrol                          # builds with the override
```

`FUNC` can be part of a name, as long as only one function matches. Generated names follow
IL2C's scheme `<Namespace>_<Type>_<Method>__<ParameterTypes>`.

Each override starts with a header that the tools read:

```c
/* mgrt override
 * function:  Microsoft_Xna_Framework_Matrix_op_Multiply__...
 * generated: 9ffb6bce7bbbd6dd
 * from:      Skinned3D/Microsoft/Xna/Framework/Matrix.c
 * ... */
```

`generated` is a hash of the generated function this override was written against.

## When the C# code changes

If IL2C generates something else for an overridden function, the build stops. This happens when
the game or the framework changes, or a translator fix changes the output:

```
coverride: the generated code changed under these overrides; compare the function with its
.generated.c copy, port the change, then `make override-accept GAME=... FUNC=...`
```

An override that silently kept the old behaviour would be a bug that is hard to find.

1. Compare the newly generated function with `<name>.generated.c`. The new version is in
   `build/games/<game>/gen/src/...`; the path is in the header's `from:` line.
2. Port the change into the override.
3. Run `make override-accept GAME=<game> FUNC=<name>`, with `OVERRIDE_DIR=overrides/all` for a
   shared override. This records the new hash and the new `.generated.c`.

If the function is no longer generated at all (renamed or removed), the game's override is
an error, and an override in `overrides/all` is skipped.

## Rules

- **Same behaviour:** An override must keep the function's meaning: arguments, return value,
  exceptions, and the objects it allocates or keeps. The GC traces references through IL2C's
  execution frames. An override that keeps object references in local variables across an
  allocation should copy the frame setup of the generated version (`il2c_link_execution_frame`)
  or call back into generated code for that part. Pure math on value types has no such
  concern.
- **sh4zam:** Its [AGENTS.md](https://github.com/gyrovorbis/sh4zam/blob/main/AGENTS.md) applies.
  Call its routines on every platform: no `#ifdef` fallback, no copied routines. Read a routine's
  documented accuracy before using it. Hand-written SH4 assembly or "faster" rewrites of sh4zam
  routines need timings from real hardware. Timings from Flycast do not count.
- **Measure, then override:** Find the hot functions first. `MGRT_PROFILE=1` (PC) or
  `DC_DEFS=-DMGRT_PROFILE` (Dreamcast) shows where a frame's time goes: game, shading,
  submission or garbage collection. Real numbers for the Dreamcast come from hardware.
- **Test it:** Run `make test`. The screenshot and game tests compare the result with MonoGame,
  with an override in place.

## Example

`overrides/all/Microsoft_Xna_Framework_Matrix_op_Multiply__...c` computes `Matrix * Matrix` with
sh4zam's `shz_mat4x4_mult`: XMTRX and FTRV on the Dreamcast, the portable C back-end on the PC.
XNA's matrices are stored in rows. Read as sh4zam's column-major matrices, they are the
transposes, so the product is taken as `B^T * A^T`. `shz_mat4x4_mult` clobbers XMTRX, which
the core loads again at every 3D draw. With this override, the game and screenshot tests are
still identical to MonoGame. No Dreamcast speedup is claimed: that needs measurements on real
hardware.
