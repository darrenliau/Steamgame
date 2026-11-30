using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Appearance;
using UnityEngine;

namespace PaperPushers.Tests
{
    /// <summary>Phase 6: the drawing canvas, face PNGs, chunked transfer and saving your face.</summary>
    public class FaceTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "pp-face-tests-" + Guid.NewGuid().ToString("N"));
            FaceStorage.DirectoryOverride = _dir;
        }

        [TearDown]
        public void TearDown()
        {
            FaceStorage.DirectoryOverride = null;
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        private static Color32 Red => FaceDrawing.Palette[4];
        private static Color32 At(FaceDrawing d, int x, int y) => d.Pixels[y * FaceDrawing.Size + x];

        // ------------------------------------------------------------------ canvas (P6.1)

        [Test]
        public void Canvas_StartsBlank_StampPaintsARoundDab()
        {
            var d = new FaceDrawing();
            Assert.That(d.IsBlank, Is.True);
            d.Stamp(100, 100, 5, Red);
            Assert.That(d.IsBlank, Is.False);
            Assert.That(At(d, 100, 100), Is.EqualTo(Red));
            Assert.That(At(d, 104, 100), Is.EqualTo(Red), "inside the radius");
            Assert.That(At(d, 104, 104).a, Is.EqualTo(0), "corner of the box is outside the circle");
            Assert.That(At(d, 107, 100).a, Is.EqualTo(0));
        }

        [Test]
        public void Canvas_EdgeStampsClipAndLinesAreContinuous()
        {
            var d = new FaceDrawing();
            Assert.DoesNotThrow(() => d.Stamp(0, 255, 11, Red));
            Assert.DoesNotThrow(() => d.Stamp(-50, 400, 11, Red));
            var line = new FaceDrawing();
            line.Line(10, 50, 200, 50, 2, Red); // a fast mouse move
            for (int x = 10; x <= 200; x++)
                Assert.That(At(line, x, 50), Is.EqualTo(Red), $"gap at x={x}");
        }

        [Test]
        public void Canvas_EraserUndoClear()
        {
            var d = new FaceDrawing();
            d.BeginStroke();
            d.Stamp(50, 50, 5, Red);
            d.BeginStroke();
            d.Stamp(50, 50, 2, FaceDrawing.Transparent); // eraser
            Assert.That(At(d, 50, 50).a, Is.EqualTo(0));
            Assert.That(d.Undo(), Is.True);
            Assert.That(At(d, 50, 50), Is.EqualTo(Red), "undo the eraser stroke");
            d.Clear();
            Assert.That(d.IsBlank, Is.True);
            Assert.That(d.Undo(), Is.True, "clear can be undone");
            Assert.That(d.IsBlank, Is.False);
        }

        [Test]
        public void Canvas_KeepsAtLeast20UndoSteps()
        {
            var d = new FaceDrawing();
            for (int i = 0; i < 40; i++)
            {
                d.BeginStroke();
                d.Stamp(i * 5 + 5, 100, 1, Red);
            }
            Assert.That(d.UndoSteps, Is.EqualTo(FaceDrawing.MaxUndo));
            Assert.That(FaceDrawing.MaxUndo, Is.GreaterThanOrEqualTo(20));
            for (int i = 0; i < FaceDrawing.MaxUndo; i++)
                Assert.That(d.Undo(), Is.True);
            Assert.That(d.Undo(), Is.False, "nothing older than the limit");
        }

        [Test]
        public void Palette_And_Brushes()
        {
            Assert.That(FaceDrawing.Palette.Length, Is.InRange(12, 16));
            Assert.That(FaceDrawing.Palette.Distinct().Count(), Is.EqualTo(FaceDrawing.Palette.Length));
            Assert.That(FaceDrawing.BrushRadii.Length, Is.EqualTo(3));
        }

        // ------------------------------------------------------------------ PNG + storage (P6.1/P6.2)

        private static FaceDrawing Sample()
        {
            var d = new FaceDrawing();
            d.Line(60, 170, 100, 170, 5, FaceDrawing.Palette[0]);   // eyes
            d.Line(156, 170, 196, 170, 5, FaceDrawing.Palette[0]);
            d.Line(70, 80, 186, 80, 5, FaceDrawing.Palette[4]);     // mouth
            return d;
        }

        [Test]
        public void Png_RoundTripsAndIsSmall()
        {
            FaceDrawing d = Sample();
            byte[] png = FaceStorage.EncodePng(d);
            Assert.That(FaceRules.IsValidFace(png, out string reason), Is.True, reason);
            Assert.That(png.Length, Is.LessThan(FaceRules.MaxPngBytes));
            Texture2D tex = FaceStorage.Decode(png);
            Assert.That(tex, Is.Not.Null);
            Assert.That(tex.GetPixels32().SequenceEqual(d.Pixels), Is.True, "lossless");
            UnityEngine.Object.DestroyImmediate(tex);
            Assert.That(FaceStorage.EncodePng(new FaceDrawing()), Is.Empty, "a blank drawing means 'no face'");
        }

        [Test]
        public void Storage_SurvivesARestart()
        {
            Assert.That(FaceStorage.TryLoad(out _), Is.False, "nothing saved yet");
            FaceDrawing d = Sample();
            FaceStorage.Save(FaceStorage.EncodePng(d));
            var reloaded = new FaceDrawing(); // "after a restart"
            Assert.That(FaceStorage.TryLoadInto(reloaded), Is.True);
            Assert.That(reloaded.Pixels.SequenceEqual(d.Pixels), Is.True);
            FaceStorage.Save(Array.Empty<byte>());
            Assert.That(File.Exists(FaceStorage.FilePath), Is.False, "saving a blank face deletes it");
        }

        [Test]
        public void Validation_RejectsBadImages()
        {
            Assert.That(FaceRules.IsValidFace(null, out _), Is.False);
            Assert.That(FaceRules.IsValidFace(new byte[100], out _), Is.False, "not a PNG");
            Assert.That(FaceRules.IsValidFace(new byte[FaceRules.MaxPngBytes + 1], out string big), Is.False);
            Assert.That(big, Does.Contain("too big"));
            var small = new Texture2D(64, 64);
            byte[] wrongSize = small.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(small);
            Assert.That(FaceRules.IsValidFace(wrongSize, out string why), Is.False);
            Assert.That(why, Does.Contain("64"));
        }

        // ------------------------------------------------------------------ chunks (P6.2)

        [Test]
        public void Chunks_ReassembleInAnyOrder()
        {
            var data = new byte[40000];
            new System.Random(3).NextBytes(data);
            var chunks = FaceRules.Chunk(data);
            Assert.That(chunks.Count, Is.EqualTo(3));
            Assert.That(chunks.All(c => c.Length <= FaceRules.ChunkBytes), Is.True);
            var a = new FaceAssembler();
            Assert.That(a.Add(1, 2, 3, chunks[2]), Is.Null);
            Assert.That(a.Add(1, 0, 3, chunks[0]), Is.Null);
            Assert.That(a.Add(1, 0, 3, chunks[0]), Is.Null, "duplicate ignored");
            byte[] whole = a.Add(1, 1, 3, chunks[1]);
            Assert.That(whole, Is.EqualTo(data));
        }

        [Test]
        public void Chunks_NewerVersionWins_StaleAndJunkIgnored()
        {
            var a = new FaceAssembler();
            Assert.That(a.Add(5, 0, 2, new byte[10]), Is.Null);
            Assert.That(a.Add(6, 0, 1, new byte[] { 1, 2, 3 }), Is.EqualTo(new byte[] { 1, 2, 3 }), "v6 replaces half-received v5");
            Assert.That(a.Add(5, 1, 2, new byte[10]), Is.Null, "stale");
            Assert.That(a.Add(7, 0, 99, new byte[10]), Is.Null, "too many chunks");
            Assert.That(a.Add(7, 3, 2, new byte[10]), Is.Null, "index out of range");
            Assert.That(a.Add(7, 0, 1, new byte[FaceRules.ChunkBytes + 1]), Is.Null, "chunk too big");
        }

        [Test]
        public void Hash_DiffersForDifferentFaces()
        {
            byte[] a = FaceStorage.EncodePng(Sample());
            var other = Sample();
            other.Stamp(128, 128, 11, Red);
            byte[] b = FaceStorage.EncodePng(other);
            Assert.That(FaceRules.Hash(a), Is.EqualTo(FaceRules.Hash((byte[])a.Clone())));
            Assert.That(FaceRules.Hash(a), Is.Not.EqualTo(FaceRules.Hash(b)));
        }
    }
}
