using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Voice;

namespace PaperPushers.Tests
{
    /// <summary>Phase 5: voice packets, the µ-law codec, the jitter buffer under bad networks, and how you hear people.</summary>
    public class VoiceTests
    {
        // ------------------------------------------------------------------ codec / packets (P5.1)

        [Test]
        public void MuLaw_RoundTripIsClose()
        {
            foreach (short s in new short[] { 0, 1, -1, 100, -100, 1000, -1000, 8000, -8000, 20000, -20000, 32767, -32768 })
            {
                short back = VoicePacket.MuLawDecode(VoicePacket.MuLawEncode(s));
                float tolerance = Math.Max(16f, Math.Abs((int)s) * 0.04f); // logarithmic: ~4% at loud levels
                Assert.That(Math.Abs(back - (int)s), Is.LessThanOrEqualTo(tolerance), $"{s} → {back}");
                Assert.That(Math.Sign(back), Is.EqualTo(Math.Sign(s)).Or.EqualTo(0), "sign kept");
            }
        }

        [Test]
        public void MuLaw_FloatsRoundTrip()
        {
            var samples = Enumerable.Range(0, 320).Select(i => 0.3f * (float)Math.Sin(2 * Math.PI * 440 * i / 16000.0)).ToArray();
            var bytes = new byte[320];
            VoicePacket.EncodeMuLaw(samples, 320, bytes);
            var back = new float[320];
            int n = VoicePacket.DecodeMuLaw(new ArraySegment<byte>(bytes), back);
            Assert.That(n, Is.EqualTo(320));
            for (int i = 0; i < n; i++)
                Assert.That(back[i], Is.EqualTo(samples[i]).Within(0.015f));
        }

        [Test]
        public void Packet_WriteThenRead()
        {
            byte[] payload = { 1, 2, 3, 4, 5 };
            byte[] p = VoicePacket.Write(VoiceCodec.MuLaw16k, true, 65535, payload, 5);
            Assert.That(VoicePacket.TryRead(p, out VoiceCodec codec, out bool start, out ushort seq, out ArraySegment<byte> data), Is.True);
            Assert.That(codec, Is.EqualTo(VoiceCodec.MuLaw16k));
            Assert.That(start, Is.True);
            Assert.That(seq, Is.EqualTo(65535));
            Assert.That(data.ToArray(), Is.EqualTo(payload));
        }

        [Test]
        public void Packet_RejectsJunk()
        {
            Assert.That(VoicePacket.TryRead(null, out _, out _, out _, out _), Is.False);
            Assert.That(VoicePacket.TryRead(new byte[] { 2, 0 }, out _, out _, out _, out _), Is.False, "too short");
            Assert.That(VoicePacket.TryRead(new byte[] { 9, 0, 0, 0, 1 }, out _, out _, out _, out _), Is.False, "unknown codec");
            Assert.That(VoicePacket.TryRead(new byte[VoicePacket.MaxPacketBytes + 1], out _, out _, out _, out _), Is.False, "too big");
            Assert.Throws<ArgumentOutOfRangeException>(() => VoicePacket.Write(VoiceCodec.Steam, false, 0, new byte[2000], 2000));
        }

        // ------------------------------------------------------------------ jitter buffer (P5.2)

        /// <summary>
        /// Simulates a talker sending 20 ms packets over a network with <paramref name="latencyMs"/> ± <paramref name="jitterMs"/>
        /// and <paramref name="loss"/> packet loss, while the audio thread pulls 256 samples every 16 ms.
        /// </summary>
        private static VoiceJitterBuffer Simulate(float latencyMs, float jitterMs, double loss, float cushionSeconds,
            IEnumerable<(double startSeconds, double seconds)> spurts, int seed = 7)
        {
            const int rate = 16000, packet = 320;
            var rng = new Random(seed);
            var buffer = new VoiceJitterBuffer(rate, cushionSeconds);
            var arrivals = new List<(double at, ushort seq, bool start)>();
            ushort seq = 0;
            foreach ((double start, double seconds) in spurts)
            {
                int packets = (int)(seconds * 50);
                for (int i = 0; i < packets; i++, seq++)
                {
                    if (rng.NextDouble() < loss)
                        continue;
                    double sent = start + i * 0.02;
                    double at = sent + (latencyMs + (rng.NextDouble() * 2 - 1) * jitterMs) / 1000.0;
                    arrivals.Add((at, seq, i == 0));
                }
            }
            arrivals.Sort((a, b) => a.at.CompareTo(b.at));

            float[] tone = Enumerable.Repeat(0.2f, packet).ToArray();
            float[] out256 = new float[256];
            double end = arrivals.Count > 0 ? arrivals[arrivals.Count - 1].at + 1.0 : 1.0;
            int next = 0;
            double nextRead = 0;
            for (double t = 0; t < end; t += 0.001)
            {
                while (next < arrivals.Count && arrivals[next].at <= t)
                {
                    buffer.Push(arrivals[next].seq, arrivals[next].start, tone, packet);
                    next++;
                }
                if (t >= nextRead)
                {
                    buffer.Read(out256, 0, 256);
                    nextRead += 0.016;
                }
            }
            return buffer;
        }

        [Test]
        public void Jitter_NoGapsAt150msLatencyWithJitterAndLoss()
        {
            VoiceJitterBuffer b = Simulate(150f, 40f, 0.02, 0.12f, new[] { (0.0, 6.0) });
            Assert.That(b.Gaps, Is.EqualTo(0), "no audible dropouts with a 120 ms cushion");
            Assert.That(b.LostPackets, Is.GreaterThan(0), "some packets were lost/late (filled with silence)");
        }

        [Test]
        public void Jitter_ALatePacketWithoutACushionIsADropout()
        {
            var data = new float[320];
            var out320 = new float[320];

            var bare = new VoiceJitterBuffer(16000, targetSeconds: 0f);
            bare.Push(0, true, data, 320);
            bare.Read(out320, 0, 320);      // plays packet 0 straight away
            bare.Read(out320, 0, 320);      // packet 1 is late: runs dry mid-sentence
            bare.Push(1, false, data, 320); // …then it turns up
            Assert.That(bare.Gaps, Is.EqualTo(1), "an audible dropout");

            var cushioned = new VoiceJitterBuffer(16000, targetSeconds: 0.04f);
            cushioned.Push(0, true, data, 320);
            cushioned.Push(1, false, data, 320);
            cushioned.Read(out320, 0, 320);
            cushioned.Read(out320, 0, 320);
            cushioned.Push(2, false, data, 320); // same lateness, but the cushion covered it
            Assert.That(cushioned.Gaps, Is.EqualTo(0));
        }

        [Test]
        public void Jitter_CushionGrowsAfterADropout()
        {
            var b = new VoiceJitterBuffer(16000, 0.12f);
            var data = new float[320];
            var out1 = new float[4000];
            for (ushort s = 0; s < 6; s++)
                b.Push(s, s == 0, data, 320);
            b.Read(out1, 0, 4000); // plays everything and runs dry
            b.Push(6, false, data, 320);
            Assert.That(b.Gaps, Is.EqualTo(1));
            Assert.That(b.TargetSeconds, Is.EqualTo(0.16f).Within(0.001f), "+40 ms");
            var big = new float[8000];
            ushort seq = 7;
            for (int i = 0; i < 10; i++)
            {
                for (int k = 0; k < 16; k++)
                    b.Push(seq++, false, data, 320); // more than any cushion, so it plays…
                b.Read(big, 0, 8000);                // …then runs dry again
            }
            b.Push(seq, false, data, 320);
            Assert.That(b.TargetSeconds, Is.EqualTo(0.3f).Within(0.001f), "capped at 300 ms");
        }

        [Test]
        public void Jitter_PausesBetweenSentencesAreNotGaps()
        {
            // Jitter under half a packet interval, so each spurt's first packet arrives first.
            VoiceJitterBuffer b = Simulate(150f, 8f, 0.0, 0.12f, new[] { (0.0, 1.0), (2.0, 1.5), (4.5, 0.5) });
            Assert.That(b.Gaps, Is.EqualTo(0));
        }

        [Test]
        public void Jitter_HoldsBackThenPlays_AndDropsLatePackets()
        {
            var b = new VoiceJitterBuffer(16000, 0.12f);
            var data = Enumerable.Repeat(0.5f, 320).ToArray();
            var out1 = new float[100];
            b.Push(0, true, data, 320);
            b.Read(out1, 0, 100);
            Assert.That(out1.All(x => x == 0f), Is.True, "still building the 120 ms cushion");
            for (ushort s = 1; s < 6; s++)
                b.Push(s, false, data, 320);
            b.Read(out1, 0, 100);
            Assert.That(out1.All(x => x == 0.5f), Is.True, "plays once 120 ms is buffered");

            b.Push(8, false, data, 320);
            Assert.That(b.LostPackets, Is.EqualTo(2), "6 and 7 missing");
            int before = b.Buffered;
            b.Push(7, false, data, 320);
            Assert.That(b.Buffered, Is.EqualTo(before), "late packet dropped");
        }

        [Test]
        public void Jitter_OverflowDropsOldest()
        {
            var b = new VoiceJitterBuffer(1000, 0.1f, capacitySeconds: 0.5f);
            var data = new float[100];
            for (ushort s = 0; s < 10; s++)
                b.Push(s, s == 0, data, 100);
            Assert.That(b.Buffered, Is.EqualTo(500));
            Assert.That(b.Overflowed, Is.EqualTo(500));
        }

        // ------------------------------------------------------------------ hearing rules (P5.2 / P5.3)

        [Test]
        public void Rules_QuieterWithDistanceSilentPast15m()
        {
            Assert.That(VoiceRules.DistanceGain(0.5f), Is.EqualTo(1f));
            Assert.That(VoiceRules.DistanceGain(8f), Is.EqualTo(0.5f));
            Assert.That(VoiceRules.DistanceGain(15f), Is.EqualTo(0f));
            Assert.That(VoiceRules.DistanceGain(3f), Is.GreaterThan(VoiceRules.DistanceGain(10f)));
        }

        [Test]
        public void Rules_WallsMuffle_PaAndPhoneIgnoreDistance()
        {
            Assert.That(VoiceRules.Gain(VoiceRoute.Positional, 8f, true), Is.EqualTo(0.5f * VoiceRules.MuffledGain).Within(1e-5f));
            Assert.That(VoiceRules.Route(true, 0, 0), Is.EqualTo(VoiceRoute.Broadcast));
            Assert.That(VoiceRules.Route(false, 1, 1), Is.EqualTo(VoiceRoute.Phone));
            Assert.That(VoiceRules.Route(false, 1, 0), Is.EqualTo(VoiceRoute.Positional), "only the person on the other end hears the call in their ear");
            Assert.That(VoiceRules.Route(false, 0, 0), Is.EqualTo(VoiceRoute.Positional));
            Assert.That(VoiceRules.Gain(VoiceRoute.Broadcast, 40f, true), Is.EqualTo(1f));
            Assert.That(VoiceRules.Gain(VoiceRoute.Phone, 40f, true), Is.EqualTo(1f));
        }
    }
}
