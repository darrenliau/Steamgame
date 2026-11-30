using System;

namespace PaperPushers.Voice
{
    /// <summary>
    /// Smooths out network jitter for one speaker (PLAN P5.2). Packets go in on the main thread; the audio thread pulls
    /// samples out. It holds back <c>target</c> seconds before playing each talk spurt, fills lost packets with silence
    /// (so timing doesn't drift), and counts <see cref="Gaps"/> — moments it ran dry in the middle of a spurt, i.e.
    /// audible dropouts. Pure C# — unit-tested with simulated latency, jitter and loss.
    /// </summary>
    public sealed class VoiceJitterBuffer
    {
        private readonly object _lock = new object();
        private readonly float[] _ring;
        private int _target;
        private readonly int _maxTarget;
        private readonly int _growStep;
        private int _read;
        private int _count;
        private bool _buffering = true;
        private bool _starved;
        private int _lastSequence = -1;
        private int _lastPacketSamples = 320;

        public int SampleRate { get; }
        /// <summary>Ran dry mid-spurt and then more of the same spurt arrived: an audible dropout.</summary>
        public int Gaps { get; private set; }
        /// <summary>Packets that never arrived (or arrived too late) — replaced with silence.</summary>
        public int LostPackets { get; private set; }
        /// <summary>Samples thrown away because the buffer was full (sender too far ahead).</summary>
        public int Overflowed { get; private set; }
        public int Buffered { get { lock (_lock) return _count; } }
        public bool Buffering { get { lock (_lock) return _buffering; } }
        /// <summary>Current cushion. Grows by 40 ms after each dropout (up to 300 ms), so a stuttery link or machine
        /// trades a little latency for no more blips.</summary>
        public float TargetSeconds { get { lock (_lock) return _target / (float)SampleRate; } }

        public VoiceJitterBuffer(int sampleRate, float targetSeconds = 0.12f, float capacitySeconds = 1f)
        {
            SampleRate = sampleRate;
            _target = Math.Max(0, (int)(sampleRate * targetSeconds));
            _maxTarget = Math.Max(_target, (int)(sampleRate * 0.3f));
            _growStep = (int)(sampleRate * 0.04f);
            _ring = new float[Math.Max(_maxTarget + 1, (int)(sampleRate * capacitySeconds))];
        }

        public void Push(ushort sequence, bool spurtStart, float[] samples, int count)
        {
            lock (_lock)
            {
                if (_lastSequence >= 0 && !spurtStart)
                {
                    int expected = (_lastSequence + 1) & 0xFFFF;
                    int missing = (sequence - expected) & 0xFFFF;
                    if (missing > 0x8000)
                        return; // older than what we've played: too late, drop it
                    if (missing > 0)
                    {
                        LostPackets += missing;
                        WriteSilence(Math.Min(missing, 10) * _lastPacketSamples);
                    }
                }
                if (_starved && !spurtStart)
                {
                    Gaps++;
                    _target = Math.Min(_maxTarget, _target + _growStep); // adapt: keep a bigger cushion from now on
                }
                _starved = false;
                if (spurtStart)
                    _buffering = true; // a fresh cushion for each talk spurt
                _lastSequence = sequence;
                if (count > 0)
                    _lastPacketSamples = count;
                for (int i = 0; i < count; i++)
                    WriteOne(samples[i]);
            }
        }

        /// <summary>Audio thread: fill <paramref name="destination"/> (silence while buffering or empty).</summary>
        public void Read(float[] destination, int offset, int count)
        {
            lock (_lock)
            {
                if (_buffering)
                {
                    if (_count >= _target && _count > 0)
                        _buffering = false;
                    else
                    {
                        Array.Clear(destination, offset, count);
                        return;
                    }
                }
                int n = Math.Min(count, _count);
                for (int i = 0; i < n; i++)
                {
                    destination[offset + i] = _ring[_read];
                    _read = (_read + 1) % _ring.Length;
                }
                _count -= n;
                if (n < count)
                {
                    Array.Clear(destination, offset + n, count - n);
                    _starved = true;
                    _buffering = true;
                }
            }
        }

        private void WriteSilence(int samples)
        {
            for (int i = 0; i < samples; i++)
                WriteOne(0f);
        }

        private void WriteOne(float sample)
        {
            if (_count == _ring.Length)
            {
                // Full: drop the oldest sample.
                _read = (_read + 1) % _ring.Length;
                _count--;
                Overflowed++;
            }
            _ring[(_read + _count) % _ring.Length] = sample;
            _count++;
        }
    }
}
