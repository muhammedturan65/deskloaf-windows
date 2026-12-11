using System;
using System.IO;
using System.Media;

namespace DeskLoaf
{
    public static class SoundEffects
    {
        private const int SampleRate = 22050;

        public static void PlayMeow()
        {
            PlaySamples(SynthesizeMeow());
        }

        public static void PlayPurr()
        {
            PlaySamples(SynthesizePurr());
        }

        public static void PlayChime()
        {
            PlaySamples(SynthesizeChime());
        }

        private static short[] SynthesizeMeow()
        {
            int count = (int)(SampleRate * 0.22);
            short[] samples = new short[count];
            double phase = 0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / count;
                double freq = t < 0.35
                    ? 580.0 + (880.0 - 580.0) * (t / 0.35)
                    : 880.0 - (880.0 - 500.0) * ((t - 0.35) / 0.65);
                double env = Math.Sin(Math.PI * t);
                phase += 2.0 * Math.PI * freq / SampleRate;
                double val = (Math.Sin(phase) * 0.7 + Math.Sin(phase * 2.0) * 0.2) * env * 0.22;
                samples[i] = (short)(val * short.MaxValue);
            }
            return samples;
        }

        private static short[] SynthesizePurr()
        {
            int count = (int)(SampleRate * 0.32);
            short[] samples = new short[count];
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / count;
                double sec = (double)i / SampleRate;
                double env = Math.Sin(Math.PI * t);
                double carrier = Math.Sin(2.0 * Math.PI * 110.0 * sec);
                double lfo = 0.5 + 0.5 * Math.Sin(2.0 * Math.PI * 24.0 * sec);
                double val = carrier * lfo * env * 0.16;
                samples[i] = (short)(val * short.MaxValue);
            }
            return samples;
        }

        private static short[] SynthesizeChime()
        {
            int count = (int)(SampleRate * 0.45);
            short[] samples = new short[count];
            for (int i = 0; i < count; i++)
            {
                double sec = (double)i / SampleRate;
                double n1 = i < count / 2
                    ? Math.Sin(2.0 * Math.PI * 523.25 * sec) * Math.Exp(-sec * 8.0)
                    : 0;
                double t2 = sec - 0.20;
                double n2 = t2 >= 0
                    ? Math.Sin(2.0 * Math.PI * 659.25 * t2) * Math.Exp(-t2 * 7.0)
                    : 0;
                double val = (n1 + n2) * 0.24;
                samples[i] = (short)(Math.Max(-1.0, Math.Min(1.0, val)) * short.MaxValue);
            }
            return samples;
        }

        private static void PlaySamples(short[] samples)
        {
            try
            {
                byte[] wav = BuildWav(samples);
                MemoryStream ms = new MemoryStream(wav);
                SoundPlayer player = new SoundPlayer(ms);
                player.Play();
            }
            catch
            {
                // Ignore audio device errors.
            }
        }

        private static byte[] BuildWav(short[] samples)
        {
            int dataBytes = samples.Length * 2;
            using (MemoryStream ms = new MemoryStream(44 + dataBytes))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new char[] { 'W', 'A', 'V', 'E' });
                bw.Write(new char[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(SampleRate);
                bw.Write(SampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new char[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++)
                {
                    bw.Write(samples[i]);
                }
                return ms.ToArray();
            }
        }
    }
}
