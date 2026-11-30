using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PaperPushers.Appearance
{
    /// <summary>
    /// "Draw your face" screen (PLAN P6.1): paint on a 256×256 canvas with 3 brush sizes and 16 colours, eraser, undo,
    /// clear. Done saves face.png and sends it to everyone; Cancel throws the changes away. While it's open your
    /// character stands still and the mouse is free. Buttons are found by name (built by the dev-scene generator).
    /// </summary>
    public class DrawingScreen : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private RawImage canvasImage;
        [SerializeField] private Text statusText;

        private static readonly string[] BrushNames = { "small", "medium", "large" };

        public static DrawingScreen Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.panel != null && Instance.panel.activeSelf;

        public FaceDrawing Drawing { get; } = new FaceDrawing();
        public int Brush { get; private set; } = 1;
        public int Colour { get; private set; }
        public bool Erasing { get; private set; }
        public Texture2D Texture => _texture;

        private Texture2D _texture;
        private Vector2Int _last;

        private void Awake()
        {
            Instance = this;
            _texture = new Texture2D(FaceDrawing.Size, FaceDrawing.Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "FaceCanvas",
            };
            if (canvasImage != null)
                canvasImage.texture = _texture;
            Wire();
            if (panel != null)
                panel.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_texture != null)
                Destroy(_texture);
        }

        private void Wire()
        {
            if (panel == null)
                return;
            foreach (Button b in panel.GetComponentsInChildren<Button>(true))
            {
                string n = b.name;
                if (n.StartsWith("Colour_") && int.TryParse(n.Substring(7), out int c))
                    b.onClick.AddListener(() => SelectColour(c));
                else if (n.StartsWith("Brush_") && int.TryParse(n.Substring(6), out int s))
                    b.onClick.AddListener(() => SelectBrush(s));
                else if (n == "Eraser") b.onClick.AddListener(() => { Erasing = true; Refresh(); });
                else if (n == "Undo") b.onClick.AddListener(() => { Drawing.Undo(); Refresh(); });
                else if (n == "Clear") b.onClick.AddListener(() => { Drawing.Clear(); Refresh(); });
                else if (n == "Done") b.onClick.AddListener(() => Close(save: true));
                else if (n == "Cancel") b.onClick.AddListener(() => Close(save: false));
            }
        }

        // ------------------------------------------------------------------ open / close

        public void Open()
        {
            if (panel == null)
                return;
            if (!FaceStorage.TryLoadInto(Drawing))
                Drawing.Load(new Color32[FaceDrawing.Size * FaceDrawing.Size]);
            // Draw through the active camera (like the HUD) so it shows up in recordings too.
            Canvas canvas = GetComponent<Canvas>();
            Camera cam = Player.FirstPersonView.ActiveOverlay != null ? Player.FirstPersonView.ActiveOverlay : Camera.main;
            if (canvas != null && cam != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = Mathf.Max(cam.nearClipPlane * 2f, 0.1f);
            }
            panel.SetActive(true);
            Player.PlayerController.ReleaseCursor();
            Refresh();
        }

        /// <summary>Done (save + send to everyone) or Cancel.</summary>
        public void Close(bool save)
        {
            if (save)
            {
                byte[] png = FaceStorage.EncodePng(Drawing);
                FaceStorage.Save(png);
                Debug.Log(png.Length > 0 ? $"[Face] Saved your face ({png.Length / 1024f:F1} KB) to {FaceStorage.FilePath}" : "[Face] Face cleared");
                AppearanceRegistry.Instance?.SubmitLocalFace(png);
            }
            if (panel != null)
                panel.SetActive(false);
        }

        public void SelectColour(int index)
        {
            Colour = Mathf.Clamp(index, 0, FaceDrawing.Palette.Length - 1);
            Erasing = false;
            Refresh();
        }

        public void SelectBrush(int index)
        {
            Brush = Mathf.Clamp(index, 0, FaceDrawing.BrushRadii.Length - 1);
            Refresh();
        }

        // ------------------------------------------------------------------ painting (from DrawingSurface or tests)

        /// <summary>Pen down at a canvas position (0–1, origin bottom-left).</summary>
        public void PenDown(Vector2 uv)
        {
            Drawing.BeginStroke();
            _last = ToPixel(uv);
            Drawing.Stamp(_last.x, _last.y, FaceDrawing.BrushRadii[Brush], Ink);
        }

        public void PenMove(Vector2 uv)
        {
            Vector2Int p = ToPixel(uv);
            Drawing.Line(_last.x, _last.y, p.x, p.y, FaceDrawing.BrushRadii[Brush], Ink);
            _last = p;
        }

        private Color32 Ink => Erasing ? FaceDrawing.Transparent : FaceDrawing.Palette[Colour];

        private static Vector2Int ToPixel(Vector2 uv) =>
            new Vector2Int(Mathf.Clamp(Mathf.FloorToInt(uv.x * FaceDrawing.Size), 0, FaceDrawing.Size - 1),
                           Mathf.Clamp(Mathf.FloorToInt(uv.y * FaceDrawing.Size), 0, FaceDrawing.Size - 1));

        private void Update()
        {
            if (!IsOpen)
                return;
            if (Drawing.Dirty)
            {
                _texture.SetPixels32(Drawing.Pixels);
                _texture.Apply(false);
                Drawing.Dirty = false;
            }
            if (Player.PlayerInputReader.EscapePressed)
                Close(save: false);
        }

        private void Refresh()
        {
            if (statusText != null)
                statusText.text = $"Brush: {BrushNames[Brush]}   ·   {(Erasing ? "Eraser" : "Colour " + (Colour + 1))}   ·   Undo steps: {Drawing.UndoSteps}";
        }
    }
}
