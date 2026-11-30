using System;
using System.Collections.Generic;

namespace PaperPushers.Appearance
{
    /// <summary>
    /// Face images over the network (PLAN P6.2): size cap, PNG validation, chunking and reassembly. Pure — unit-tested.
    /// </summary>
    public static class FaceRules
    {
        public const int MaxPngBytes = 64 * 1024;
        public const int ChunkBytes = 16 * 1024;
        public const int MaxChunks = (MaxPngBytes + ChunkBytes - 1) / ChunkBytes;

        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <summary>A real 256×256 PNG within the size cap? (Checks the signature and the IHDR header only.)</summary>
        public static bool IsValidFace(byte[] png, out string reason)
        {
            reason = null;
            if (png == null || png.Length == 0)
            {
                reason = "empty";
                return false;
            }
            if (png.Length > MaxPngBytes)
            {
                reason = $"too big ({png.Length / 1024} KB > {MaxPngBytes / 1024} KB)";
                return false;
            }
            if (png.Length < 33)
            {
                reason = "not a PNG";
                return false;
            }
            for (int i = 0; i < PngSignature.Length; i++)
            {
                if (png[i] != PngSignature[i])
                {
                    reason = "not a PNG";
                    return false;
                }
            }
            // First chunk must be IHDR: width and height big-endian at bytes 16–23.
            if (png[12] != 'I' || png[13] != 'H' || png[14] != 'D' || png[15] != 'R')
            {
                reason = "not a PNG";
                return false;
            }
            int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            if (width != FaceDrawing.Size || height != FaceDrawing.Size)
            {
                reason = $"wrong size ({width}×{height})";
                return false;
            }
            return true;
        }

        public static List<byte[]> Chunk(byte[] data)
        {
            var chunks = new List<byte[]>();
            for (int offset = 0; offset < data.Length; offset += ChunkBytes)
            {
                int n = Math.Min(ChunkBytes, data.Length - offset);
                var c = new byte[n];
                Buffer.BlockCopy(data, offset, c, 0, n);
                chunks.Add(c);
            }
            return chunks;
        }

        /// <summary>FNV-1a, to compare faces across windows in tests and bot logs.</summary>
        public static uint Hash(byte[] data)
        {
            uint h = 2166136261;
            if (data != null)
            {
                foreach (byte b in data)
                {
                    h ^= b;
                    h *= 16777619;
                }
            }
            return h;
        }
    }

    /// <summary>Puts one face back together from its chunks (a newer version replaces a half-received older one).</summary>
    public sealed class FaceAssembler
    {
        private byte[][] _parts;
        private int _received;
        private int _version = int.MinValue;

        /// <summary>Returns the whole image when the last chunk of a version arrives, else null.</summary>
        public byte[] Add(int version, int index, int count, byte[] data)
        {
            if (count <= 0 || count > FaceRules.MaxChunks || index < 0 || index >= count || data == null || data.Length > FaceRules.ChunkBytes)
                return null;
            if (version < _version)
                return null; // stale
            if (version != _version || _parts == null || _parts.Length != count)
            {
                _version = version;
                _parts = new byte[count][];
                _received = 0;
            }
            if (_parts[index] != null)
                return null; // duplicate
            _parts[index] = data;
            _received++;
            if (_received < count)
                return null;

            int total = 0;
            foreach (byte[] p in _parts)
                total += p.Length;
            if (total > FaceRules.MaxPngBytes)
                return null;
            var whole = new byte[total];
            int offset = 0;
            foreach (byte[] p in _parts)
            {
                Buffer.BlockCopy(p, 0, whole, offset, p.Length);
                offset += p.Length;
            }
            _parts = null;
            return whole;
        }
    }
}
