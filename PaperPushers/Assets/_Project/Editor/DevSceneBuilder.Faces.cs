using System.Linq;
using PaperPushers.Appearance;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Phase 6 content: the paper face on every player's head (one quad per body variant, parented to its Head bone so
    /// it follows the animation), the "Draw your face" screen + EventSystem, and the AppearanceRegistry on the Match.
    /// </summary>
    public static partial class DevSceneBuilder
    {
        // Where the paper face sits relative to the Head bone (in the character's bind pose, facing +Z).
        private const float FaceForward = 0.115f;
        private const float FaceUp = 0.085f;
        private const float FaceSize = 0.2f;

        private static void AddFaces(GameObject player, CharacterRigBuilder.Result human)
        {
            Shader unlit = Shader.Find("Unlit/Transparent");
            CreateMaterial("PaperFace", Color.white, unlit);
            Material mat = Materials["PaperFace"];

            var renderers = new System.Collections.Generic.List<Object>();
            foreach (Transform head in human.Root.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Head"))
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "PaperFace";
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.transform.SetPositionAndRotation(head.position + Vector3.forward * FaceForward + Vector3.up * FaceUp,
                    Quaternion.LookRotation(Vector3.back)); // visible side faces the way the character looks
                quad.transform.localScale = Vector3.one * FaceSize;
                quad.transform.SetParent(head, worldPositionStays: true);
                var r = quad.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
                renderers.Add(r);
            }

            PlayerFace face = player.AddComponent<PlayerFace>();
            SetArray(face, "faces", renderers.ToArray());
        }

        /// <summary>The "Draw your face" screen: canvas, palette, brushes, tools. Its own overlay canvas + an EventSystem.</summary>
        private static void BuildDrawingScreen()
        {
            if (Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            var root = new GameObject("DrawingScreen", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.one;
            prt.offsetMin = prt.offsetMax = Vector2.zero;
            panel.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.92f);

            UiText("Title", panel.transform, new Vector2(0f, 320f), new Vector2(900f, 50f), 34, Color.white).text = "Draw your face";
            UiText("Hint", panel.transform, new Vector2(-170f, 285f), new Vector2(560f, 30f), 18, new Color(0.8f, 0.85f, 0.95f)).text =
                "It goes on your head for everyone to see. Empty = your normal face.";

            // Paper backdrop + the canvas itself (512 px on screen for a 256 px drawing).
            Image paper = UiImage("Paper", panel.transform, null, new Vector2(-170f, -10f), new Vector2(530f, 530f), new Color(0.94f, 0.92f, 0.86f));
            paper.raycastTarget = false;
            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(panel.transform, false);
            var crt = (RectTransform)canvasGo.transform;
            crt.anchoredPosition = new Vector2(-170f, -10f);
            crt.sizeDelta = new Vector2(512f, 512f);
            RawImage raw = canvasGo.AddComponent<RawImage>();
            raw.raycastTarget = true;

            // Palette 4×4.
            for (int i = 0; i < FaceDrawing.Palette.Length; i++)
            {
                int col = i % 4, row = i / 4;
                Color32 c = FaceDrawing.Palette[i];
                UiButton($"Colour_{i}", panel.transform, new Vector2(230f + col * 56f, 200f - row * 56f), new Vector2(48f, 48f), "", c);
            }
            string[] brushes = { "S", "M", "L" };
            for (int i = 0; i < brushes.Length; i++)
                UiButton($"Brush_{i}", panel.transform, new Vector2(230f + i * 70f, -40f), new Vector2(60f, 44f), brushes[i], new Color(0.25f, 0.28f, 0.35f));
            UiButton("Eraser", panel.transform, new Vector2(300f, -100f), new Vector2(200f, 44f), "Eraser", new Color(0.35f, 0.3f, 0.3f));
            UiButton("Undo", panel.transform, new Vector2(250f, -160f), new Vector2(100f, 44f), "Undo", new Color(0.25f, 0.28f, 0.35f));
            UiButton("Clear", panel.transform, new Vector2(360f, -160f), new Vector2(100f, 44f), "Clear", new Color(0.45f, 0.2f, 0.2f));
            UiButton("Done", panel.transform, new Vector2(250f, -240f), new Vector2(100f, 50f), "Done", new Color(0.2f, 0.5f, 0.25f));
            UiButton("Cancel", panel.transform, new Vector2(360f, -240f), new Vector2(100f, 50f), "Cancel", new Color(0.3f, 0.3f, 0.3f));
            Text status = UiText("Status", panel.transform, new Vector2(-170f, -300f), new Vector2(560f, 30f), 18, new Color(0.85f, 0.9f, 1f));

            DrawingScreen screen = root.AddComponent<DrawingScreen>();
            SetProperty(screen, "panel", p => p.objectReferenceValue = panel);
            SetProperty(screen, "canvasImage", p => p.objectReferenceValue = raw);
            SetProperty(screen, "statusText", p => p.objectReferenceValue = status);
            DrawingSurface surface = canvasGo.AddComponent<DrawingSurface>();
            SetProperty(surface, "screen", p => p.objectReferenceValue = screen);
            panel.SetActive(false);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = 5;
        }

        private static Button UiButton(string name, Transform parent, Vector2 position, Vector2 size, string label, Color colour)
        {
            Image image = UiImage(name, parent, null, position, size, colour);
            image.raycastTarget = true;
            Button b = image.gameObject.AddComponent<Button>();
            ColorBlock cb = b.colors;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            b.colors = cb;
            if (!string.IsNullOrEmpty(label))
                UiText("Label", image.transform, Vector2.zero, size, 22, Color.white).text = label;
            return b;
        }
    }
}
