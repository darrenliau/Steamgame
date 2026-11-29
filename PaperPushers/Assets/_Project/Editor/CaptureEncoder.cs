using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Turns FrameRecorder output (frames/frame_00001.png + frames/index.csv) into .mp4 videos
    /// using Unity's built-in MediaEncoder — no ffmpeg needed.
    ///
    /// Command line (editor must be closed):
    ///   Unity.exe -batchmode -projectPath PaperPushers -executeMethod PaperPushers.EditorTools.CaptureEncoder.EncodeBatch
    ///             [-captureRoot &lt;dir&gt;] [-combine &lt;dirA&gt;|&lt;dirB&gt; -combineOut &lt;file.mp4&gt;] -logFile -
    /// Encodes every &lt;captureRoot&gt;/**/frames folder to &lt;that folder's parent&gt;/&lt;name&gt;.mp4.
    /// -combine additionally makes one side-by-side video, aligning the two recordings by wall-clock time.
    /// </summary>
    public static class CaptureEncoder
    {
        private const int Fps = 15;

        public static string DefaultCaptureRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "TestResults", "Captures"));

        [MenuItem("Paper Pushers/Testing/Encode Test Captures")]
        public static void EncodeMenu()
        {
            int count = EncodeAll(DefaultCaptureRoot);
            EditorUtility.RevealInFinder(DefaultCaptureRoot);
            Debug.Log($"[Capture] Encoded {count} video(s) under {DefaultCaptureRoot}");
        }

        public static void EncodeBatch()
        {
            int exitCode = 0;
            try
            {
                // -captureRoot may list several folders separated by '|'.
                foreach (string root in (Arg("-captureRoot") ?? DefaultCaptureRoot).Split('|'))
                {
                    int count = EncodeAll(root);
                    Debug.Log($"[Capture] Encoded {count} video(s) under {root}");
                }

                string combine = Arg("-combine");
                string combineOut = Arg("-combineOut");
                if (!string.IsNullOrEmpty(combine) && !string.IsNullOrEmpty(combineOut))
                {
                    string[] parts = combine.Split('|');
                    EncodeSideBySide(Path.Combine(parts[0], "frames"), Path.Combine(parts[1], "frames"), combineOut);
                    Debug.Log($"[Capture] Side-by-side video: {combineOut}");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }

            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
        }

        /// <summary>Encode every frames/ folder under root. Returns how many videos were written.</summary>
        public static int EncodeAll(string root)
        {
            if (!Directory.Exists(root))
                return 0;
            int count = 0;
            foreach (string framesDir in Directory.GetDirectories(root, "frames", SearchOption.AllDirectories))
            {
                string parent = Directory.GetParent(framesDir).FullName;
                string output = Path.Combine(parent, Path.GetFileName(parent) + ".mp4");
                if (EncodeFolder(framesDir, output))
                    count++;
            }
            return count;
        }

        public static bool EncodeFolder(string framesDir, string outputMp4)
        {
            string[] files = FrameFiles(framesDir);
            if (files.Length == 0)
                return false;

            Texture2D first = Load(files[0]);
            int w = first.width - first.width % 2, h = first.height - first.height % 2;
            UnityEngine.Object.DestroyImmediate(first);

            using (MediaEncoder encoder = CreateEncoder(outputMp4, w, h))
            {
                var frame = new Texture2D(w, h, TextureFormat.RGBA32, false);
                foreach (string file in files)
                {
                    Texture2D src = Load(file);
                    Blit(src, frame, 0);
                    UnityEngine.Object.DestroyImmediate(src);
                    encoder.AddFrame(frame);
                }
                UnityEngine.Object.DestroyImmediate(frame);
            }
            Debug.Log($"[Capture] {outputMp4} ({files.Length} frames)");
            return true;
        }

        /// <summary>Two recordings side by side, matched by the wall-clock time each frame was captured.</summary>
        public static void EncodeSideBySide(string framesA, string framesB, string outputMp4)
        {
            List<(long ms, string file)> a = ReadIndex(framesA);
            List<(long ms, string file)> b = ReadIndex(framesB);
            if (a.Count == 0 || b.Count == 0)
                throw new InvalidOperationException("Both recordings need frames to combine.");

            // Cover the whole span of both recordings; a side that hasn't started / has ended shows its nearest frame.
            long start = Math.Min(a[0].ms, b[0].ms);
            long end = Math.Max(a[a.Count - 1].ms, b[b.Count - 1].ms);

            Texture2D probe = Load(a[0].file);
            int w = probe.width - probe.width % 2, h = probe.height - probe.height % 2;
            UnityEngine.Object.DestroyImmediate(probe);

            using (MediaEncoder encoder = CreateEncoder(outputMp4, w * 2, h))
            {
                var frame = new Texture2D(w * 2, h, TextureFormat.RGBA32, false);
                string lastA = null, lastB = null;
                Texture2D texA = null, texB = null;
                for (long t = start; t <= end; t += 1000 / Fps)
                {
                    string fa = Nearest(a, t), fb = Nearest(b, t);
                    if (fa != lastA) { if (texA != null) UnityEngine.Object.DestroyImmediate(texA); texA = Load(fa); lastA = fa; }
                    if (fb != lastB) { if (texB != null) UnityEngine.Object.DestroyImmediate(texB); texB = Load(fb); lastB = fb; }
                    Blit(texA, frame, 0);
                    Blit(texB, frame, w);
                    encoder.AddFrame(frame);
                }
                if (texA != null) UnityEngine.Object.DestroyImmediate(texA);
                if (texB != null) UnityEngine.Object.DestroyImmediate(texB);
                UnityEngine.Object.DestroyImmediate(frame);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static MediaEncoder CreateEncoder(string path, int w, int h)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var video = new VideoTrackAttributes
            {
                frameRate = new MediaRational(Fps),
                width = (uint)w,
                height = (uint)h,
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
            };
            return new MediaEncoder(path, video);
        }

        private static string[] FrameFiles(string framesDir) =>
            Directory.Exists(framesDir)
                ? Directory.GetFiles(framesDir, "frame_*.png").OrderBy(f => f, StringComparer.Ordinal).ToArray()
                : Array.Empty<string>();

        private static List<(long, string)> ReadIndex(string framesDir)
        {
            var list = new List<(long, string)>();
            string index = Path.Combine(framesDir, "index.csv");
            if (!File.Exists(index))
                return list;
            foreach (string line in File.ReadLines(index).Skip(1))
            {
                string[] cols = line.Split(',');
                if (cols.Length < 2 || !int.TryParse(cols[0], out int n) ||
                    !long.TryParse(cols[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms))
                    continue;
                string file = Path.Combine(framesDir, $"frame_{n:D5}.png");
                if (File.Exists(file))
                    list.Add((ms, file));
            }
            return list;
        }

        private static string Nearest(List<(long ms, string file)> frames, long t)
        {
            // Latest frame captured at or before t (or the first one if t is before the recording started).
            string best = frames[0].file;
            foreach ((long ms, string file) f in frames)
            {
                if (f.ms > t)
                    break;
                best = f.file;
            }
            return best;
        }

        private static Texture2D Load(string file)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(file));
            return tex;
        }

        /// <summary>Copy src into dst at x offset (cropping/padding to dst's height).</summary>
        private static void Blit(Texture2D src, Texture2D dst, int xOffset)
        {
            int w = Mathf.Min(src.width, dst.width - xOffset);
            int h = Mathf.Min(src.height, dst.height);
            Color32[] pixels = src.GetPixels32();
            var row = new Color32[w];
            for (int y = 0; y < h; y++)
            {
                Array.Copy(pixels, y * src.width, row, 0, w);
                dst.SetPixels32(xOffset, y, w, 1, row);
            }
            dst.Apply(false);
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
