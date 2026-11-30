using System;

namespace PaperPushers.Audio
{
    /// <summary>The game's sound effects (PLAN P7.3).</summary>
    public enum SfxId
    {
        Footstep,
        Snore,
        MicrowaveDing,
        Copier,
        BossWhistle,
        Caught,
        TaskComplete,
        Chatter,
        ShiftBell,
        Fanfare,
    }

    /// <summary>
    /// Greybox sound effects made from maths (no audio files, no licences): tones, noise and envelopes. Pure C# —
    /// each sound is a float[] at <see cref="SampleRate"/>, unit-tested for length, loudness and clipping.
    /// Replaced by recorded sounds in the art/audio pass (P9).
    /// </summary>
    public static class SfxSynth
    {
        public const int SampleRate = 22050;

        public static float[] Make(SfxId id)
        {
            switch (id)
            {
                case SfxId.Footstep: return Footstep();
                case SfxId.Snore: return Snore();
                case SfxId.MicrowaveDing: return Bell(1320f, 1.2f, 0.5f);
                case SfxId.Copier: return Copier();
                case SfxId.BossWhistle: return Whistle();
                case SfxId.Caught: return Sequence(0.18f, 0.5f, 523f, 392f, 330f, 262f);
                case SfxId.TaskComplete: return Sequence(0.09f, 0.4f, 523f, 659f, 784f, 1047f);
                case SfxId.Chatter: return Chatter();
                case SfxId.ShiftBell: return Bell(880f, 1.5f, 0.45f);
                case SfxId.Fanfare: return Sequence(0.16f, 0.45f, 392f, 523f, 659f, 784f, 659f, 784f, 1047f);
                default: return new float[1];
            }
        }

        // ------------------------------------------------------------------ building blocks

        private static float[] Buffer(float seconds) => new float[Math.Max(1, (int)(seconds * SampleRate))];

        /// <summary>A soft thud: low sine + a short burst of noise, very quick decay.</summary>
        private static float[] Footstep()
        {
            float[] s = Buffer(0.12f);
            var rng = new Random(11);
            for (int i = 0; i < s.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = (float)Math.Exp(-t * 45f);
                s[i] = env * (0.5f * (float)Math.Sin(2 * Math.PI * 90 * t) + 0.25f * (float)(rng.NextDouble() * 2 - 1));
            }
            return s;
        }

        /// <summary>"Zzz": filtered noise swelling in and out, with a low rumble.</summary>
        private static float[] Snore()
        {
            float[] s = Buffer(1.4f);
            var rng = new Random(3);
            float lp = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = (float)Math.Sin(Math.PI * t / 1.4f);
                lp += 0.06f * ((float)(rng.NextDouble() * 2 - 1) - lp);
                s[i] = 0.6f * env * (lp * 2.2f + 0.35f * (float)Math.Sin(2 * Math.PI * 70 * t) * (float)Math.Sin(2 * Math.PI * 9 * t));
            }
            return s;
        }

        /// <summary>A struck bell: a few harmonics with an exponential ring-out.</summary>
        private static float[] Bell(float freq, float seconds, float volume)
        {
            float[] s = Buffer(seconds);
            for (int i = 0; i < s.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = (float)Math.Exp(-t * 4.5f);
                s[i] = volume * env * (float)(Math.Sin(2 * Math.PI * freq * t) + 0.5 * Math.Sin(2 * Math.PI * freq * 2.76 * t) + 0.25 * Math.Sin(2 * Math.PI * freq * 5.4 * t)) / 1.75f;
            }
            return s;
        }

        /// <summary>Copier: a mechanical whirr and a bright click.</summary>
        private static float[] Copier()
        {
            float[] s = Buffer(0.9f);
            var rng = new Random(7);
            for (int i = 0; i < s.Length; i++)
            {
                float t = i / (float)SampleRate;
                float whirr = 0.25f * (float)Math.Sin(2 * Math.PI * (180 + 40 * Math.Sin(2 * Math.PI * 6 * t)) * t);
                float scan = 0.12f * (float)(rng.NextDouble() * 2 - 1) * (float)Math.Abs(Math.Sin(2 * Math.PI * 3 * t));
                float click = t < 0.03f ? 0.6f * (float)(1 - t / 0.03f) * (float)(rng.NextDouble() * 2 - 1) : 0f;
                float env = t > 0.75f ? (0.9f - t) / 0.15f : 1f;
                s[i] = env * (whirr + scan) + click;
            }
            return s;
        }

        /// <summary>The Boss's two-tone whistle ("Oi!").</summary>
        private static float[] Whistle()
        {
            float[] s = Buffer(0.7f);
            double phase = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = i / (float)SampleRate;
                float freq = t < 0.3f ? 1800f + 600f * t / 0.3f : 2400f - 1400f * (t - 0.3f) / 0.4f;
                phase += 2 * Math.PI * freq / SampleRate;
                float env = Math.Min(1f, t / 0.02f) * (t > 0.6f ? (0.7f - t) / 0.1f : 1f);
                s[i] = 0.45f * env * (float)Math.Sin(phase) * (1f + 0.15f * (float)Math.Sin(2 * Math.PI * 30 * t));
            }
            return s;
        }

        /// <summary>Muffled office murmur.</summary>
        private static float[] Chatter()
        {
            float[] s = Buffer(1f);
            var rng = new Random(5);
            float lp = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float t = i / (float)SampleRate;
                lp += 0.12f * ((float)(rng.NextDouble() * 2 - 1) - lp);
                float syllables = 0.5f + 0.5f * (float)Math.Sin(2 * Math.PI * 5 * t + 2 * Math.Sin(2 * Math.PI * 1.3 * t));
                s[i] = 0.5f * lp * syllables * (float)Math.Sin(Math.PI * t);
            }
            return s;
        }

        /// <summary>Notes one after another, each a short plucked tone.</summary>
        private static float[] Sequence(float noteSeconds, float volume, params float[] freqs)
        {
            float[] s = Buffer(noteSeconds * freqs.Length + 0.3f);
            int noteLen = (int)(noteSeconds * SampleRate);
            for (int n = 0; n < freqs.Length; n++)
            {
                int start = n * noteLen;
                int len = Math.Min(s.Length - start, noteLen + (int)(0.3f * SampleRate));
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)SampleRate;
                    float env = Math.Min(1f, t / 0.005f) * (float)Math.Exp(-t * 7f);
                    s[start + i] += volume * env * (float)(Math.Sin(2 * Math.PI * freqs[n] * t) + 0.3 * Math.Sin(4 * Math.PI * freqs[n] * t)) / 1.3f;
                }
            }
            for (int i = 0; i < s.Length; i++)
                s[i] = Math.Max(-1f, Math.Min(1f, s[i]));
            return s;
        }
    }
}
