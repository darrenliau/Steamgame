using System;
using System.IO;
using UnityEngine;

namespace PaperPushers.Appearance
{
    /// <summary>
    /// Your face on disk (PLAN P6.1): <c>face.png</c> in <see cref="Application.persistentDataPath"/>, so it survives a
    /// restart. Also the face settings (P6.3). Steam Cloud sync comes with the Steam release work (P9).
    /// </summary>
    public static class FaceStorage
    {
        private const string HidePref = "pp.hideDrawings";

        /// <summary>Folder to use instead of persistentDataPath (tests).</summary>
        public static string DirectoryOverride { get; set; }

        public static string FilePath => Path.Combine(DirectoryOverride ?? Application.persistentDataPath, "face.png");

        public static void Save(byte[] png)
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (png == null || png.Length == 0)
            {
                if (File.Exists(path))
                    File.Delete(path);
                return;
            }
            File.WriteAllBytes(path, png);
        }

        public static bool TryLoad(out byte[] png)
        {
            png = null;
            try
            {
                if (!File.Exists(FilePath))
                    return false;
                png = File.ReadAllBytes(FilePath);
                return FaceRules.IsValidFace(png, out _);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Face] Couldn't read {FilePath}: {e.Message}");
                return false;
            }
        }

        /// <summary>Local safety setting: show everyone with their normal face instead of their drawing.</summary>
        public static bool HideCustomDrawings
        {
            get => PlayerPrefs.GetInt(HidePref, 0) == 1;
            set => PlayerPrefs.SetInt(HidePref, value ? 1 : 0);
        }

        // ------------------------------------------------------------------ PNG <-> pixels

        public static byte[] EncodePng(FaceDrawing drawing)
        {
            if (drawing == null || drawing.IsBlank)
                return Array.Empty<byte>();
            var tex = new Texture2D(FaceDrawing.Size, FaceDrawing.Size, TextureFormat.RGBA32, false);
            tex.SetPixels32(drawing.Pixels);
            tex.Apply(false);
            byte[] png = tex.EncodeToPNG();
            Dispose(tex);
            return png;
        }

        /// <summary>PNG → a face texture (bilinear, clamped). Null if it isn't a valid face.</summary>
        public static Texture2D Decode(byte[] png)
        {
            if (!FaceRules.IsValidFace(png, out _))
                return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Face" };
            if (!tex.LoadImage(png, false) || tex.width != FaceDrawing.Size || tex.height != FaceDrawing.Size)
            {
                Dispose(tex);
                return null;
            }
            return tex;
        }

        private static void Dispose(Texture2D tex)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(tex);
            else
                UnityEngine.Object.DestroyImmediate(tex);
        }

        public static bool TryLoadInto(FaceDrawing drawing)
        {
            if (!TryLoad(out byte[] png))
                return false;
            Texture2D tex = Decode(png);
            if (tex == null)
                return false;
            drawing.Load(tex.GetPixels32());
            Dispose(tex);
            return true;
        }
    }
}
