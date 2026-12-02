# xnapipe

Content pipeline: runs MonoGame's importers and processors (NuGet
`MonoGame.Framework.Content.Pipeline` 3.8.1) on a game's `Content.mgcb` with the parameters
given there, and hands the results to the baker of one platform, which writes the content
package (`docs/package-format.md`). No XNB is written, no GraphicsDevice is needed.

```
xnapipe --platform pc|dreamcast --content <dir with Content.mgcb> --out content.xpk
        [--assets <file>] [--files <file>] [--reference <extension.dll>]... [--readers-out <file>]
```

**XACT:** XACT projects (`.xap`, XactImporter) are read by `Xact.cs`, because MonoGame 3.8 has no
XACT build. Each wave becomes a sound asset. The project goes into the `.xgs` file, and the
banks into `.xwb`/`.xsb` files; the file names are those of the banks' Windows files, in the
project's directory. Paths in the project are matched without regard to case. These assets are
always kept, because games open them by path.

**Pipeline extensions:** A game's own importers and processors come from `--reference` or from
`/reference:` lines in Content.mgcb. Processors derived from `ModelProcessor` (XNA's
SkinnedModelProcessor) build models: skinned materials become SkinnedEffect, and the `Tag` is
compiled into an XNB. Other content from such importers and processors is compiled into XNB
objects (type 7); textures such a processor builds (`context.BuildAsset`) are named as MonoGame
names them (`<dir of the asset>/<source name>_0`), and the XNB refers to them relative to the
asset, as MonoGame's writer does. `--readers-out` writes the reader names these XNBs use, for mgrtlink. An
extension written for XNA 4.0 or MonoGame 3.x is built against MonoGame 3.8.1 by
`tools/gameproj/pipelineproj.py` (`GAME_PIPELINE_<name>` in the Makefile).

| Asset | Importer + processor | Baked as |
|---|---|---|
| texture | TextureImporter + TextureProcessor (PNG, PSD, ...) | type 1 in the platform's format |
| font | FontDescriptionImporter + FontDescriptionProcessor | type 2, atlas as type 1; a DXT3 atlas (`TextureFormat=Compressed`) is decoded first, so the pixels match MonoGame's |
| `/copy:` files | - | type 5 (raw) |
| sound, song | not yet | left out with a message |

Bakers (`Bakers/`): `PcBaker` (RGBA8, any size), `PspBaker` (RGBA8, powers of two 8..512, PCM audio), `DreamcastBaker` (RGB565/ARGB1555/ARGB4444,
power of two 8..1024, larger images scaled down to fit; as the Godot Retro Runtime's
dreamcast_baker.gd).
