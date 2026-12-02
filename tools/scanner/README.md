# mgrtscan, the API scanner

Answers "does this game run on our subset?" before anything is ported (milestone 2).

```
make scan          # all games in targets.json -> build/scan/<game>.md, summary.md, scan.json
make scan-docs     # and copy the reports to docs/api-scan/
```

## How it works

- **Sources** (`SourceScanner.cs`): Roslyn compilation of the game's sources against the .NET 8
  reference assemblies and the game's libraries (MonoGame 3.5 from the 2D Platformer's `Libs/`).
  Every external symbol counts, including operators, user-defined conversions, `foreach`
  (GetEnumerator/MoveNext/Current/Dispose), collection initializers, implicit base
  constructors and overridden framework methods (`Game.Update` must be called by the runtime).
  Attributes are ignored (the translator ignores them).
- **Libraries without sources** (`IlScanner.cs`, e.g. Farseer): Cecil, only the code reachable
  from what the game's sources use (calls, `newobj`, delegates, static constructors, all
  virtual methods of instantiated types).
- **IDs**: documentation comment IDs (`M:Microsoft.Xna.Framework.Vector2.#ctor(System.Single,System.Single)`),
  identical for both scanners.
- **Manifest** (what we support): the `.txt` files in `manifest/` plus what is read from the
  implementation itself: the public API of the mini BCL (`--manifest-assembly`) and the
  functions in the IL2C runtime headers (`--manifest-headers`). As the implementation grows,
  the manifest grows with it.
- **Features**: reflection, `dynamic`, `async`, real threading (threads, tasks,
  thread pool), `unsafe`/`stackalloc`, finalizers, native P/Invoke block a game. `System.Linq`
  is supported (mini BCL; its members are checked like any other API). Exception
  filters, iterators, string interpolation and tuples are listed as
  translator work.

Projects are read without MSBuild: old-style `.csproj` files list their sources in `<Compile>`
items, which is all the scanner needs. (`MSBuildWorkspace`; it cannot load
these .NET Framework 4.5 projects with Windows MonoGame install paths under Linux.)

## Files

- `targets.json`: the games and their libraries (paths relative to the repository root)
- `manifest/xna.txt`: XNA API provided by `framework/` (empty until milestone 3)
- `manifest/runtime-extra.txt`: what the IL2C runtime provides without a header declaration

`mgrtscan manifest-from <dll>` and `mgrtscan manifest-from-headers <dir>` print the generated parts.
