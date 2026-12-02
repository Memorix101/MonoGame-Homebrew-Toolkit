# IL2C runtime (vendored)

C runtime of IL2C (https://github.com/kekyo/IL2C, Apache-2.0, see `LICENSE`): object model,
GC, exceptions (setjmp/longjmp) and the mini BCL natives used by translated code.

Same upstream commit as the translator; upstream version and our changes are listed in
`tools/translator/il2c/README.md`. Build with `-DIL2C_RETRO` on the consoles.
