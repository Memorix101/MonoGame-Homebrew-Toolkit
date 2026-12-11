# Content package format (version 1)

A package (`.xpk`) holds the content of one game, baked for exactly one platform. It is the
contract between `tools/xnapipe` (writer) and `runtime/core/mgrt_package.c` (reader). Change all
of them and this file together, and bump the version.

Like the Godot Retro Runtime's `.rpk`, with one difference: XNA games load content one asset at
a time (`Content.Load<T>(name)`) and unload it again, so the runtime reads the header, the asset
table and the string table once when the game starts, and each asset when it is loaded.

## General rules

- All multi-byte values are stored in the byte order of the target platform; the loader never
  swaps. Floats are 32-bit IEEE 754.
- The header, every table and every asset start at a file offset that is a multiple of 4.
- An asset is read into one 4-byte aligned block and used in place.
- Strings are UTF-8, zero terminated, referenced by their byte offset into the string table.
- A `table` is two u32: file offset, then the number of entries (or the size in bytes).

## Header (32 bytes)

| Offset | Type    | Field        | Meaning                                          |
|-------:|---------|--------------|--------------------------------------------------|
| 0      | char[4] | `magic`      | `"XPKG"`                                         |
| 4      | u8      | `platform`   | 1 PC (also SDL2 and the web), 2 Dreamcast, 3 PSP, 4 Wii, 5 Xbox |
| 5      | u8      | `big_endian` | 0 little-endian, 1 big-endian                     |
| 6      | u16     | `version`    | 1                                                |
| 8      | u32     | `file_size`  | size of the whole file                           |
| 12     | table   | `assets`     | asset table, count = number of assets            |
| 20     | table   | `strings`    | string table, count = size in bytes              |
| 28     | u32     | reserved     | 0                                                |

`magic`, `platform` and `big_endian` are read as single bytes first, so a package for the wrong
platform or byte order is reported as such.

## Asset table (16 bytes per asset)

| Offset | Type | Field    | Meaning                                                  |
|-------:|------|----------|----------------------------------------------------------|
| 0      | u32  | `name`   | string offset: the asset name as `Content.Load` uses it  |
| 4      | u8   | `type`   | 1 texture, 2 font, 3 sound, 4 song, 5 raw file, 6 model  |
| 5      | u8[3]| pad      | 0                                                        |
| 8      | u32  | `offset` | file offset of the asset data                            |
| 12     | u32  | `size`   | size of the asset data in bytes                          |

Asset names are the build path from `Content.mgcb` without extension, with `/` as separator
(`Sprites/Player`). The runtime compares them without regard to case and accepts `\` for `/`,
as XNA on Windows does. Raw files (type 5) keep their extension (`Levels/0.txt`).

## Texture asset (type 1)

A 16-byte header, then the pixels, row by row from the top (`stored_width` per row).

| Offset | Type | Field            | Meaning                                                     |
|-------:|------|------------------|-------------------------------------------------------------|
| 0      | u16  | `stored_width`   | size of the stored pixel block                              |
| 2      | u16  | `stored_height`  |                                                             |
| 4      | u16  | `content_width`  | the image inside the block (top left), after downscaling    |
| 6      | u16  | `content_height` |                                                             |
| 8      | u16  | `width`          | the size the game sees (`Texture2D.Width/Height`), the size |
| 10     | u16  | `height`         | of the processed source image                                |
| 12     | u8   | `format`         | pixel format, see below                                     |
| 13     | u8   | `flags`          | bit 0: alpha is premultiplied                               |
| 14     | u16  | `stored_rows`    | rows stored after the header; 0 means `stored_height`. Rows below are never sampled (a platform can leave them out, the Dreamcast stores `content_height + 1`) |

Source rectangles of SpriteBatch are in `width`/`height` pixels; the runtime maps them to
texture coordinates with `content / (width * stored)`. A platform pads to its size rules
(power of two on the Dreamcast, see the baker) by repeating the last row and column, so
filtering at the edge does not pick up a foreign colour.

`flags` bit 1: **paged texture**, for images larger than the platform's limit (Dreamcast:
1024 x 1024, PSP: 512 x 512, Wii and Xbox: 1024 x 1024). `format` is 0, `stored_width/height` are the page size, `width/height` the
image. After the header: `u16 cols, u16 rows, u32 pad`, then per page (row by row) `u32
offset, u32 size` (from the start of the asset), then the pages, each a texture asset of this
layout (its `width/height` are the page's part of the image). The runtime reads a page when a
sprite from it is drawn first; a sprite whose source rectangle covers several pages is drawn as
one part per page.

| Format | Name     | Bytes per pixel | Platforms |
|-------:|----------|----------------:|-----------|
| 1      | RGBA8    | 4 (R, G, B, A)  | PC, PSP, Wii, Xbox |
| 2      | RGB565   | 2               | Dreamcast, PSP with `PSP_TEXTURES=16`, Xbox with `XBOX_TEXTURES=16` |
| 3      | ARGB1555 | 2               | Dreamcast, PSP with `PSP_TEXTURES=16`, Xbox with `XBOX_TEXTURES=16` |
| 4      | ARGB4444 | 2               | Dreamcast, PSP with `PSP_TEXTURES=16`, Xbox with `XBOX_TEXTURES=16` |

The 16-bit formats have red in the high bits (RGB565: `r << 11 | g << 5 | b`) on every
platform (a u16 in the platform's byte order); the PSP's runtime swaps red and blue into the
GU's order when it loads them. The Wii's runtime rearranges the rows into GX's 4x4 tiles when
it loads them.

The pixels are what MonoGame's TextureProcessor produced (colour key, premultiplied alpha as
configured in `Content.mgcb`).

## Raw file (type 5)

The bytes of the file, unchanged (level text files, maps). Opened by `TitleContainer.OpenStream`
and `File` through the runtime's IO layer.

## Font asset (type 2)

A SpriteFont as MonoGame's FontDescriptionProcessor produced it: a glyph table and the glyph
atlas, which is stored as a texture asset (type 1 layout) inside the font asset.

| Offset | Type | Field            | Meaning                                                  |
|-------:|------|------------------|----------------------------------------------------------|
| 0      | i32  | `line_spacing`   | `SpriteFont.LineSpacing`                                 |
| 4      | f32  | `spacing`        | `SpriteFont.Spacing`                                     |
| 8      | u32  | `default_char`   | `SpriteFont.DefaultCharacter`, `0xFFFFFFFF` for none      |
| 12     | u32  | `glyph_count`    |                                                          |
| 16     | u32  | `texture_offset` | offset of the atlas from the start of the font asset     |
| 20     | u32  | `texture_size`   | size of the atlas (texture asset layout)                 |
| 24     | glyph[glyph_count] |  | 48 bytes each, sorted by character                      |

Glyph: `u32 character` (UTF-16 code unit), `i32[4] bounds` (x, y, width, height in the atlas,
in its `width`/`height` pixels), `i32[4] cropping` (x, y, width, height), `f32[3] kerning`
(left side bearing, width, right side bearing).

## Sound effect (type 3) and song (type 4)

A 32-byte header, then the data. Sound effects (`SoundEffect`) are loaded into the platform's
sound memory as a whole; songs (`Song`, played by `MediaPlayer`) are streamed from the asset,
which stays in memory while the song is loaded.

| Offset | Type | Field         | Meaning                                                   |
|-------:|------|---------------|-----------------------------------------------------------|
| 0      | u32  | `sample_rate` | Hz                                                        |
| 4      | u16  | `channels`    | 1 or 2                                                    |
| 6      | u8   | `format`      | see below                                                 |
| 7      | u8   | pad           | 0                                                         |
| 8      | u32  | `frames`      | sample frames (one sample per channel)                    |
| 12     | u32  | `loop_start`  | frames, from SoundEffectProcessor (loop points of a WAV)  |
| 16     | u32  | `loop_length` | frames                                                    |
| 20     | u32  | `duration_ms` | `SoundEffect.Duration` / `Song.Duration`                  |
| 24     | u32  | `data_size`   | bytes of data after the header                            |
| 28     | u32  | reserved      | 0                                                         |

| Format | Name             | Data                                                      | Platforms        |
|-------:|------------------|-----------------------------------------------------------|------------------|
| 1      | PCM16            | 16-bit samples, channels interleaved                      | PC, Wii, Xbox (sounds); PSP |
| 2      | AICA ADPCM       | 4-bit Yamaha ADPCM, low nibble first; stereo interleaved per frame (right channel low nibble, left high), as KallistiOS' `wav2adpcm` | Dreamcast (songs) |
| 3      | Ogg Vorbis       | the file SongProcessor writes for DesktopGL               | PC, Wii, Xbox (songs)  |
| 4      | PCM16 planar     | 16-bit samples, all of the first channel, then the second | Dreamcast (sounds) |

The audio is what MonoGame's importers and SoundEffectProcessor / SongProcessor produce (with
`Quality` from `Content.mgcb`); a baker may lower the rate and the channels for its platform
(the Dreamcast baker documents its rules).

## XNB object (type 7)

An object as MonoGame's `ContentCompiler` writes it, uncompressed: the output of a game's own
importer and processor (a content pipeline extension loaded with `xnapipe --reference` or
`/reference:`), or of a MonoGame processor without a baker here. The XNB format is unchanged:
`XNB`, platform, version 5, flags, size, the reader names with versions, the shared resource
count, the object, the shared resources. The runtime reads it with `ContentReader`
(framework/xna/Content/ContentReader.cs); the readers it names are made by mgrtlink from the
list xnapipe writes (`--readers-out`).

## Cube map (type 8)

A `TextureCube` from a DDS cube map (TextureImporter + TextureProcessor, the processor's
parameters applied): `u32 size`, then the six faces in XNA's order (PositiveX, NegativeX,
PositiveY, NegativeY, PositiveZ, NegativeZ), each `size` x `size` RGBA8, top row first. The
same on every platform: the core keeps cube maps as RGBA and hands them to the platform as a cube
map (PC) or a sphere map it makes (Dreamcast; runtime/core/mgrt_cube.c).

## Model (type 6)

What MonoGame's importer (`FbxImporter` reads .fbx, .obj, .x, ... through Assimp; `XImporter`,
`OpenAssetImporter`) and `ModelProcessor` produce with the parameters of `Content.mgcb`
(tools/xnapipe/Model.cs). In the platform's byte order like the rest of the package; for a
big-endian platform (Wii) the vertex data is turned round per element (floats, the packed
`Color` and `Byte4` as 4 bytes, shorts and halves as 2), as the game's own vertex structs are
in memory there. Strings
are `u32 length` + UTF-8 + padding to 4 bytes; matrices are 16 `f32` in XNA order (M11, M12,
..., M44); every block is padded to 4 bytes.

```
u32 version (2; 1 has no tag)
u32 bone_count, then per bone: string name, i32 parent (-1: none), matrix transform
u32 root bone
u32 vertex_buffer_count, then per buffer:
    u32 vertex_count, u32 stride, u32 element_count,
    element_count x (u32 offset, u32 format, u32 usage, u32 usage_index)   (XNA's enum values)
    vertex_count * stride bytes
u32 index_buffer_count, then per buffer: u32 count, u32 wide (1: u32 indices, 0: u16), indices
u32 mesh_count, then per mesh:
    string name, i32 parent bone, f32 x 4 bounding sphere (center, radius), u32 part_count,
    per part: u32 vertex buffer, u32 index buffer, u32 vertex_offset, u32 num_vertices,
              u32 start_index, u32 primitive_count (triangle list),
              u32 material (1 BasicMaterialContent, 0 other: drawn with BasicEffect),
              f32 x 3 diffuse, f32 alpha, f32 x 3 emissive, f32 x 3 specular, f32 specular power,
              u32 vertex colours, string texture (asset name or ""),
              material 2 only: u32 weights per vertex
u32 tag_size, then tag_size bytes: the model's Tag as an XNB (type 7's format), 0: no tag
```

Material kinds: 1 `BasicMaterialContent` (BasicEffect), 2 `SkinnedMaterialContent`
(SkinnedEffect), 0 another material (drawn with BasicEffect). A processor derived from
`ModelProcessor` (XNA's SkinnedModelProcessor, ...) is run like ModelProcessor; its Tag
(SkinningData, ...) is compiled with MonoGame's `ContentCompiler`.

Material values left unset get the defaults MonoGame's BasicEffect writer uses (diffuse 1,
alpha 1, emissive 0, specular 1, power 16). Textures of materials are built by MonoGame's
`MaterialProcessor` and stored as texture assets of their own, named `<model>_0`, `_1`, ...
(one asset per source file and parameters, shared by the models that use it).
