// The natives of the runtime core this assembly calls (runtime/core/mgrt_core.c).
// "__Internal": statically linked C functions (see tools/translator/il2c, fix 2).

using System;
using System.Runtime.InteropServices;

namespace Microsoft.Xna.Framework
{
    internal static class Native
    {
        [DllImport("__Internal")] public static extern int mgrt_core_game_init(int backBufferWidth, int backBufferHeight);
        [DllImport("__Internal")] public static extern void mgrt_core_game_end();
        [DllImport("__Internal")] public static extern int mgrt_core_should_quit();
        [DllImport("__Internal")] public static extern long mgrt_core_time_us();
        [DllImport("__Internal")] public static extern int mgrt_core_deterministic();
        [DllImport("__Internal")] public static extern void mgrt_core_clear(uint packedAbgr);
        [DllImport("__Internal")] public static extern void mgrt_core_present();
        [DllImport("__Internal")] public static extern void mgrt_core_viewport(int x, int y, int width, int height);
        [DllImport("__Internal")] public static extern void mgrt_core_resize(int backBufferWidth, int backBufferHeight);
        [DllImport("__Internal")] public static extern int mgrt_core_pad_connected(int index);
        [DllImport("__Internal")] public static extern uint mgrt_core_pad_buttons(int index);
        [DllImport("__Internal")] public static extern float mgrt_core_pad_axis(int index, int axis);
        [DllImport("__Internal")] public static extern uint mgrt_core_keys(int word);
        [DllImport("__Internal")] public static extern int mgrt_core_pad_has(int index);
        [DllImport("__Internal")] public static extern int mgrt_core_pad_vibrate(int index, float left, float right);
        [DllImport("__Internal")] public static extern int mgrt_core_mouse(int field);
        [DllImport("__Internal")] public static extern void mgrt_core_mouse_set(int x, int y);
        [DllImport("__Internal")] public static extern void mgrt_core_mouse_visible(int visible);
        [DllImport("__Internal")] public static extern void mgrt_core_log(string text);

        // content and textures (runtime/core/mgrt_graphics.c)
        [DllImport("__Internal")] public static extern int mgrt_content_find(string name);
        [DllImport("__Internal")] public static extern int mgrt_content_type(int asset);
        [DllImport("__Internal")] public static extern int mgrt_content_size(int asset);
        [DllImport("__Internal")] public static extern void mgrt_content_copy(int asset, byte[] buffer);
        [DllImport("__Internal")] public static extern int mgrt_texture_load(int asset, out int width, out int height);
        [DllImport("__Internal")] public static extern void mgrt_texture_unload(int handle);
        [DllImport("__Internal")] public static extern void mgrt_texture_size(int handle, out int width, out int height);
        [DllImport("__Internal")] public static extern int mgrt_texture_create(int width, int height);
        [DllImport("__Internal")] public static extern int mgrt_texture_create_target(int width, int height);
        [DllImport("__Internal")] public static extern void mgrt_core_set_target(int handle);
        [DllImport("__Internal")] public static extern void mgrt_core_scissor(int enabled, int x, int y, int width, int height);
        [DllImport("__Internal")] public static extern void mgrt_3d_effect(float[] block, int texture);
        [DllImport("__Internal")] public static extern void mgrt_3d_state(int blend, int linear, int wrap, int depth, int cull);
        [DllImport("__Internal")] public static extern void mgrt_3d_sampler2(int linear, int wrap);
        [DllImport("__Internal")] public static extern void mgrt_3d_bones(float[] bones, int weightsPerVertex);
        [DllImport("__Internal")] public static extern int mgrt_cube_create(int size);
        [DllImport("__Internal")] public static extern void mgrt_cube_free(int handle);
        [DllImport("__Internal")] public static extern int mgrt_cube_data(int handle, int face, int x, int y, int width, int height, Array data, int startIndex, int set);
        [DllImport("__Internal")] public static extern int mgrt_3d_sphere_visible(float x, float y, float z, float radius);
        [DllImport("__Internal")] public static extern int mgrt_3d_draw(int primitiveType, Array vertices, int vertexOffset, int vertexCount,
                                                                       Array indices, int indexOffset, int primitiveCount, int[] layout);
        [DllImport("__Internal")] public static extern void mgrt_copy_elements(Array from, int fromIndex, Array to, int toIndex, int count);
        [DllImport("__Internal")] public static extern int mgrt_element_size(Array array);
        [DllImport("__Internal")] public static extern int mgrt_copy_strided(Array from, int fromByte, int fromStride, Array to, int toByte, int toStride, int size, int count);
        [DllImport("__Internal")] public static extern int mgrt_texture_set_data(int handle, int x, int y, int width, int height, Array data, int startIndex, int elementCount);
        [DllImport("__Internal")] public static extern int mgrt_texture_get_data(int handle, int x, int y, int width, int height, Array data, int startIndex, int elementCount);
        [DllImport("__Internal")] public static extern int mgrt_font_load(int asset, out int lineSpacing, out float spacing, out int defaultChar, out int glyphCount);
        [DllImport("__Internal")] public static extern int mgrt_font_texture(int font);
        [DllImport("__Internal")] public static extern void mgrt_font_glyph(int font, int index, out int character,
            out int bx, out int by, out int bw, out int bh, out int cx, out int cy, out int cw, out int ch,
            out float left, out float width, out float right);
        [DllImport("__Internal")] public static extern void mgrt_font_unload(int font);

        // audio (runtime/core/mgrt_audio.c)
        [DllImport("__Internal")] public static extern int mgrt_sound_load(int asset, out int durationMs);
        [DllImport("__Internal")] public static extern int mgrt_sound_create(byte[] buffer, int offset, int count, int sampleRate, int channels, int loopStart, int loopLength, out int durationMs);
        [DllImport("__Internal")] public static extern int mgrt_stream_open(int sampleRate, int channels);
        [DllImport("__Internal")] public static extern void mgrt_stream_close(int stream);
        [DllImport("__Internal")] public static extern int mgrt_stream_submit(int stream, byte[] buffer, int offset, int count);
        [DllImport("__Internal")] public static extern int mgrt_stream_pending(int stream);
        [DllImport("__Internal")] public static extern void mgrt_stream_play(int stream);
        [DllImport("__Internal")] public static extern void mgrt_stream_pause(int stream, int paused);
        [DllImport("__Internal")] public static extern void mgrt_stream_stop(int stream);
        [DllImport("__Internal")] public static extern void mgrt_stream_set(int stream, float volume, float pitch, float pan);
        [DllImport("__Internal")] public static extern void mgrt_sound_unload(int sound);
        [DllImport("__Internal")] public static extern int mgrt_sound_play(int sound, float volume, float pitch, float pan, int loop);
        [DllImport("__Internal")] public static extern void mgrt_voice_stop(int voice);
        [DllImport("__Internal")] public static extern void mgrt_voice_pause(int voice, int paused);
        [DllImport("__Internal")] public static extern void mgrt_voice_set(int voice, float volume, float pitch, float pan);
        [DllImport("__Internal")] public static extern int mgrt_voice_active(int voice);
        [DllImport("__Internal")] public static extern int mgrt_song_load(int asset, out int durationMs);
        [DllImport("__Internal")] public static extern void mgrt_song_unload(int song);
        [DllImport("__Internal")] public static extern int mgrt_song_play(int song, int repeat);
        [DllImport("__Internal")] public static extern void mgrt_song_stop();
        [DllImport("__Internal")] public static extern void mgrt_song_pause(int paused);
        [DllImport("__Internal")] public static extern void mgrt_song_volume(float volume);
        [DllImport("__Internal")] public static extern void mgrt_song_repeat(int repeat);
        [DllImport("__Internal")] public static extern int mgrt_song_active();
        [DllImport("__Internal")] public static extern int mgrt_song_position_ms();

        // SpriteBatch
        [DllImport("__Internal")] public static extern void mgrt_sb_begin(int sortMode, int blend, int linear, int wrap, ref Matrix matrix);
        [DllImport("__Internal")] public static extern void mgrt_sb_draw(int texture, float x, float y, float w, float h,
            float originX, float originY, float rotation, float u0, float v0, float u1, float v1, uint color, float depth);
        [DllImport("__Internal")] public static extern void mgrt_sb_end();
    }
}
