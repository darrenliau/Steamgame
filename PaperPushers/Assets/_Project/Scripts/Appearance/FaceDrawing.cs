using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.Appearance
{
    /// <summary>
    /// The face you draw (PLAN P6.1; GDD §9): a 256×256 pixel canvas painted with round brush stamps from a fixed
    /// palette, with an eraser (back to transparent — the head shows through), undo (30 strokes) and clear.
    /// Plain C# over a Color32[] so it's fast and unit-tested; <see cref="DrawingScreen"/> shows it.
    /// </summary>
    public sealed class FaceDrawing
    {
        public const int Size = 256;
        public const int MaxUndo = 30;

        /// <summary>16 colours: inks, skin, hair and bright marker colours.</summary>
        public static readonly Color32[] Palette =
        {
            new Color32(20, 20, 24, 255), new Color32(255, 255, 255, 255), new Color32(110, 110, 118, 255), new Color32(200, 200, 205, 255),
            new Color32(226, 52, 48, 255), new Color32(245, 140, 40, 255), new Color32(250, 214, 60, 255), new Color32(90, 190, 70, 255),
            new Color32(30, 110, 60, 255), new Color32(60, 200, 220, 255), new Color32(50, 110, 230, 255), new Color32(30, 40, 110, 255),
            new Color32(150, 70, 200, 255), new Color32(245, 130, 190, 255), new Color32(120, 72, 40, 255), new Color32(240, 196, 160, 255),
        };

        /// <summary>Small / medium / large brush radius in pixels.</summary>
        public static readonly int[] BrushRadii = { 2, 5, 11 };

        public static readonly Color32 Transparent = new Color32(0, 0, 0, 0);

        private readonly List<Color32[]> _undo = new List<Color32[]>();

        public Color32[] Pixels { get; } = new Color32[Size * Size];
        /// <summary>Changed since the texture was last updated.</summary>
        public bool Dirty { get; set; }
        public int UndoSteps => _undo.Count;

        public bool IsBlank
        {
            get
            {
                foreach (Color32 c in Pixels)
                {
                    if (c.a != 0)
                        return false;
                }
                return true;
            }
        }

        /// <summary>Call when the pen goes down: remembers the canvas so the whole stroke can be undone.</summary>
        public void BeginStroke() => PushUndo();

        /// <summary>A filled round dab. Out-of-canvas parts are clipped.</summary>
        public void Stamp(int cx, int cy, int radius, Color32 colour)
        {
            radius = Math.Max(0, radius);
            int r2 = radius * radius + radius; // slightly rounder small brushes
            int x0 = Math.Max(0, cx - radius), x1 = Math.Min(Size - 1, cx + radius);
            int y0 = Math.Max(0, cy - radius), y1 = Math.Min(Size - 1, cy + radius);
            for (int y = y0; y <= y1; y++)
            {
                int dy = y - cy;
                for (int x = x0; x <= x1; x++)
                {
                    int dx = x - cx;
                    if (dx * dx + dy * dy <= r2)
                        Pixels[y * Size + x] = colour;
                }
            }
            Dirty = true;
        }

        /// <summary>Stamps along a line so fast mouse moves still draw a continuous stroke.</summary>
        public void Line(int ax, int ay, int bx, int by, int radius, Color32 colour)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)) / Math.Max(1f, radius * 0.5f)));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Stamp((int)Math.Round(ax + (bx - ax) * t), (int)Math.Round(ay + (by - ay) * t), radius, colour);
            }
        }

        public bool Undo()
        {
            if (_undo.Count == 0)
                return false;
            Color32[] last = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            Array.Copy(last, Pixels, Pixels.Length);
            Dirty = true;
            return true;
        }

        public void Clear()
        {
            PushUndo();
            for (int i = 0; i < Pixels.Length; i++)
                Pixels[i] = Transparent;
            Dirty = true;
        }

        /// <summary>Load a saved face (no undo history).</summary>
        public void Load(Color32[] pixels)
        {
            if (pixels == null || pixels.Length != Pixels.Length)
                throw new ArgumentException("A face is 256×256 pixels.", nameof(pixels));
            Array.Copy(pixels, Pixels, Pixels.Length);
            _undo.Clear();
            Dirty = true;
        }

        private void PushUndo()
        {
            if (_undo.Count == MaxUndo)
                _undo.RemoveAt(0);
            _undo.Add((Color32[])Pixels.Clone());
        }
    }
}
