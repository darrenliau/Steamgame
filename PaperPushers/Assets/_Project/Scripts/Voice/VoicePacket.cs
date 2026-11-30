using System;

namespace PaperPushers.Voice
{
    /// <summary>How a voice packet's payload is encoded.</summary>
    public enum VoiceCodec : byte
    {
        /// <summary>Steam Voice (SteamUser.GetVoice / DecompressVoice) — the real microphone path.</summary>
        Steam = 1,
        /// <summary>8-bit µ-law PCM at 16 kHz (G.711) — test tones and bots, works without Steam.</summary>
        MuLaw16k = 2,
    }

    /// <summary>
    /// Voice packet framing and the µ-law codec (PLAN P5.1). Pure — unit-tested.
    /// Layout: [codec][flags][seq lo][seq hi][payload…]; flags bit 0 = first packet of a talk spurt.
    /// </summary>
    public static class VoicePacket
    {
        public const int HeaderSize = 4;
        public const int MuLawSampleRate = 16000;
        /// <summary>Keep packets well under one unreliable datagram.</summary>
        public const int MaxPacketBytes = 1100;

        public static byte[] Write(VoiceCodec codec, bool spurtStart, ushort sequence, byte[] payload, int length)
        {
            if (length < 0 || length > MaxPacketBytes - HeaderSize)
                throw new ArgumentOutOfRangeException(nameof(length));
            var packet = new byte[HeaderSize + length];
            packet[0] = (byte)codec;
            packet[1] = (byte)(spurtStart ? 1 : 0);
            packet[2] = (byte)(sequence & 0xFF);
            packet[3] = (byte)(sequence >> 8);
            Buffer.BlockCopy(payload, 0, packet, HeaderSize, length);
            return packet;
        }

        public static bool TryRead(byte[] packet, out VoiceCodec codec, out bool spurtStart, out ushort sequence, out ArraySegment<byte> payload)
        {
            codec = default;
            spurtStart = false;
            sequence = 0;
            payload = default;
            if (packet == null || packet.Length < HeaderSize || packet.Length > MaxPacketBytes)
                return false;
            codec = (VoiceCodec)packet[0];
            if (codec != VoiceCodec.Steam && codec != VoiceCodec.MuLaw16k)
                return false;
            spurtStart = (packet[1] & 1) != 0;
            sequence = (ushort)(packet[2] | (packet[3] << 8));
            payload = new ArraySegment<byte>(packet, HeaderSize, packet.Length - HeaderSize);
            return true;
        }

        // ------------------------------------------------------------------ µ-law (G.711)

        private const int Bias = 0x84;
        private const int Clip = 32635;

        public static byte MuLawEncode(short sample)
        {
            int s = sample;
            int sign = s < 0 ? 0x80 : 0;
            if (s < 0)
                s = -s;
            if (s > Clip)
                s = Clip;
            s += Bias;
            int exponent = 7;
            for (int mask = 0x4000; (s & mask) == 0 && exponent > 0; mask >>= 1)
                exponent--;
            int mantissa = (s >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        public static short MuLawDecode(byte value)
        {
            int u = ~value & 0xFF;
            int sign = u & 0x80;
            int exponent = (u >> 4) & 0x07;
            int mantissa = u & 0x0F;
            int sample = (((mantissa << 3) + Bias) << exponent) - Bias;
            return (short)(sign != 0 ? -sample : sample);
        }

        /// <summary>Floats (−1…1) → µ-law bytes.</summary>
        public static void EncodeMuLaw(float[] samples, int count, byte[] destination)
        {
            for (int i = 0; i < count; i++)
            {
                float f = samples[i] < -1f ? -1f : samples[i] > 1f ? 1f : samples[i];
                destination[i] = MuLawEncode((short)(f * 32767f));
            }
        }

        /// <summary>µ-law bytes → floats (−1…1). Returns the sample count.</summary>
        public static int DecodeMuLaw(ArraySegment<byte> payload, float[] destination)
        {
            int n = Math.Min(payload.Count, destination.Length);
            for (int i = 0; i < n; i++)
                destination[i] = MuLawDecode(payload.Array[payload.Offset + i]) / 32768f;
            return n;
        }

        /// <summary>16-bit little-endian PCM bytes (Steam's decompressed output) → floats.</summary>
        public static int DecodePcm16(byte[] pcm, int byteCount, float[] destination)
        {
            int n = Math.Min(byteCount / 2, destination.Length);
            for (int i = 0; i < n; i++)
                destination[i] = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8)) / 32768f;
            return n;
        }
    }
}
