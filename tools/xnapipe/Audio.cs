// Audio for the bakers: MonoGame's importers (WavImporter, Mp3Importer, OggImporter,
// WmaImporter) and processors (SoundEffectProcessor, SongProcessor) run as in MGCB; both use
// the ffmpeg that comes with MonoGame.Framework.Content.Pipeline. The bakers get 16-bit PCM
// (and, for songs, the Ogg Vorbis file SongProcessor writes for DesktopGL).

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Audio;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;

namespace Mgrt.Pipeline
{
    internal sealed class Audio
    {
        public int SampleRate, Channels;
        public short[] Pcm;          // interleaved frames
        public int LoopStart, LoopLength;
        public int DurationMs;
        public byte[] Vorbis;        // songs: SongProcessor's .ogg (DesktopGL)

        public int Frames => Pcm != null ? Pcm.Length / Channels : 0;

        // Box-filtered resampling and down-mixing (enough for the consoles' lower rates).
        public Audio Convert(int sampleRate, int channels)
        {
            if (sampleRate >= SampleRate && channels >= Channels) return this;
            sampleRate = Math.Min(sampleRate, SampleRate);
            channels = Math.Min(channels, Channels);
            int frames = Frames;
            int outFrames = (int)((long)frames * sampleRate / SampleRate);
            var pcm = new short[outFrames * channels];
            double ratio = (double)SampleRate / sampleRate;
            for (int i = 0; i < outFrames; i++)
            {
                double start = i * ratio, end = Math.Min(frames, (i + 1) * ratio);
                for (int c = 0; c < channels; c++)
                {
                    double sum = 0, weight = 0;
                    for (int s = (int)start; s < end; s++)
                    {
                        double w = Math.Min(s + 1, end) - Math.Max(s, start);
                        double v = 0;
                        if (channels == Channels) v = Pcm[s * Channels + c];
                        else { for (int k = 0; k < Channels; k++) v += Pcm[s * Channels + k]; v /= Channels; }
                        sum += v * w;
                        weight += w;
                    }
                    pcm[i * channels + c] = (short)Math.Clamp(Math.Round(weight > 0 ? sum / weight : 0), short.MinValue, short.MaxValue);
                }
            }
            return new Audio
            {
                SampleRate = sampleRate, Channels = channels, Pcm = pcm,
                LoopStart = (int)((long)LoopStart * sampleRate / SampleRate),
                LoopLength = (int)((long)LoopLength * sampleRate / SampleRate),
                DurationMs = DurationMs, Vorbis = Vorbis,
            };
        }

        public static bool IsAudioImporter(string importer) =>
            importer == "WavImporter" || importer == "Mp3Importer" || importer == "OggImporter" || importer == "WmaImporter";

        private static AudioContent Import(string importer, string source, ContentImporterContext context)
        {
            switch (importer)
            {
                case "WavImporter": return new WavImporter().Import(source, context);
                case "Mp3Importer": return new Mp3Importer().Import(source, context);
                case "OggImporter": return new OggImporter().Import(source, context);
                case "WmaImporter": return new WmaImporter().Import(source, context);
                default: throw new NotSupportedException(importer);
            }
        }

        // SoundEffectProcessor's output: WAVEFORMATEX + data. For anything but 16-bit PCM
        // (lower Quality settings give ADPCM) the source is converted to PCM again.
        public static Audio ProcessSound(MgcbItem item, string source, ContentBuildLogger logger, string temp,
            Action<object, Dictionary<string, string>> applyParameters)
        {
            var content = Import(item.Importer, source, new ImporterContext(logger, temp));
            var processor = new SoundEffectProcessor();
            applyParameters(processor, item.Parameters);
            var result = processor.Process(content, new ProcessorContext(logger, temp, source, new OpaqueDataDictionary()));
            var format = (byte[])Field(result, "format");
            var data = (byte[])Field(result, "data");
            int tag = BitConverter.ToUInt16(format, 0), channels = BitConverter.ToUInt16(format, 2);
            int rate = BitConverter.ToInt32(format, 4), bits = BitConverter.ToUInt16(format, 14);
            var audio = new Audio
            {
                LoopStart = (int)Field(result, "loopStart"),
                LoopLength = (int)Field(result, "loopLength"),
                DurationMs = (int)Field(result, "duration"),
            };
            if (tag == 1 && bits == 16)
            {
                audio.SampleRate = rate;
                audio.Channels = channels;
                audio.Pcm = ToShorts(data);
            }
            else
            {
                var pcm = ToPcm(item, source, logger, temp);
                audio.SampleRate = pcm.SampleRate;
                audio.Channels = pcm.Channels;
                audio.Pcm = pcm.Pcm;
            }
            if (audio.LoopLength == 0) audio.LoopLength = audio.Frames - audio.LoopStart;
            return audio;
        }

        // A song: SongProcessor's Ogg Vorbis file (what MonoGame plays on DesktopGL), and the
        // source as PCM for platforms that store it in their own format.
        public static Audio ProcessSong(MgcbItem item, string source, ContentBuildLogger logger, string temp,
            Action<object, Dictionary<string, string>> applyParameters, bool needPcm, bool needVorbis)
        {
            var audio = new Audio();
            if (needVorbis)
            {
                var content = Import(item.Importer, source, new ImporterContext(logger, temp));
                var processor = new SongProcessor();
                applyParameters(processor, item.Parameters);
                var context = new ProcessorContext(logger, temp, source, new OpaqueDataDictionary());
                var result = processor.Process(content, context);
                var file = Path.Combine(Path.GetDirectoryName(context.OutputFilename), (string)Field(result, "fileName"));
                audio.Vorbis = File.ReadAllBytes(file);
                audio.DurationMs = (int)((TimeSpan)Field(result, "duration")).TotalMilliseconds;
            }
            var pcm = ToPcm(item, source, logger, temp);
            audio.SampleRate = pcm.SampleRate;
            audio.Channels = pcm.Channels;
            if (needPcm) audio.Pcm = pcm.Pcm;
            if (!needVorbis) audio.DurationMs = (int)((long)pcm.Pcm.Length / pcm.Channels * 1000 / pcm.SampleRate);
            audio.LoopLength = pcm.Pcm.Length / pcm.Channels;
            return audio;
        }

        private static Audio ToPcm(MgcbItem item, string source, ContentBuildLogger logger, string temp)
        {
            var content = Import(item.Importer, source, new ImporterContext(logger, temp));
            var wav = Path.Combine(temp, Path.GetFileNameWithoutExtension(source) + ".pcm.wav");
            content.ConvertFormat(ConversionFormat.Pcm, ConversionQuality.Best, wav);
            return ReadWav(File.ReadAllBytes(wav));
        }

        private static Audio ReadWav(byte[] b)
        {
            int pos = 12, channels = 0, rate = 0, bits = 0;
            short[] pcm = null;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int size = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ")
                {
                    channels = BitConverter.ToUInt16(b, pos + 10);
                    rate = BitConverter.ToInt32(b, pos + 12);
                    bits = BitConverter.ToUInt16(b, pos + 22);
                }
                else if (id == "data")
                {
                    if (bits != 16) throw new InvalidDataException("expected 16-bit PCM from ffmpeg, got " + bits + " bits");
                    size = Math.Min(size, b.Length - pos - 8);
                    var data = new byte[size];
                    Array.Copy(b, pos + 8, data, 0, size);
                    pcm = ToShorts(data);
                }
                pos += 8 + size + (size & 1);
            }
            if (pcm == null) throw new InvalidDataException("no data chunk in the converted WAV");
            return new Audio { SampleRate = rate, Channels = channels, Pcm = pcm };
        }

        private static short[] ToShorts(byte[] data)
        {
            var pcm = new short[data.Length / 2];
            Buffer.BlockCopy(data, 0, pcm, 0, pcm.Length * 2);
            return pcm;
        }

        private static object Field(object o, string name) =>
            o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
    }

    // The AICA's 4-bit ADPCM (Yamaha), as KallistiOS' utils/wav2adpcm encodes it: even
    // samples in the low nibble; stereo interleaved per sample pair, right channel in the
    // low nibble, left in the high one (what snd_stream's snd_adpcm_split expects).
    internal static class AicaAdpcm
    {
        private static readonly int[] StepTable = { 230, 230, 230, 230, 307, 409, 512, 614 };

        private static void Step(int code, ref int history, ref int stepSize)
        {
            int sign = code & 8, delta = code & 7;
            int diff = ((1 + (delta << 1)) * stepSize) >> 3;
            int nstep = (StepTable[delta] * stepSize) >> 8;
            diff = Math.Clamp(diff, 0, 32767);
            int value = sign != 0 ? history - diff : history + diff;
            stepSize = Math.Clamp(nstep, 127, 24576);
            history = Math.Clamp(value, -32768, 32767);
        }

        // One channel, `count` samples starting at `offset` with `stride`: count/2 bytes.
        private static byte[] EncodeChannel(short[] pcm, int offset, int stride, int count)
        {
            var output = new byte[(count + 1) / 2];
            int history = 0, stepSize = 127;
            for (int i = 0; i < count; i++)
            {
                int step = (pcm[offset + i * stride] & -8) - history;
                int code = (int)Math.Min(7u, ((uint)Math.Abs(step) << 16) / (uint)(stepSize << 14));
                if (step < 0) code |= 8;
                if ((i & 1) == 0) output[i >> 1] = (byte)(code & 15);
                else output[i >> 1] |= (byte)(code << 4);
                Step(code, ref history, ref stepSize);
            }
            return output;
        }

        public static byte[] Encode(Audio audio)
        {
            int frames = audio.Frames;
            if (audio.Channels == 1) return EncodeChannel(audio.Pcm, 0, 1, frames);
            var left = EncodeChannel(audio.Pcm, 0, 2, frames);
            var right = EncodeChannel(audio.Pcm, 1, 2, frames);
            var output = new byte[frames];
            for (int i = 0; i < frames; i++)
            {
                int r = (right[i >> 1] >> ((i & 1) * 4)) & 15;
                int l = (left[i >> 1] >> ((i & 1) * 4)) & 15;
                output[i] = (byte)(r | (l << 4));
            }
            return output;
        }
    }
}
