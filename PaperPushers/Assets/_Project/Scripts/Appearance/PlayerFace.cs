using FishNet.Object;
using UnityEngine;

namespace PaperPushers.Appearance
{
    /// <summary>
    /// Shows a player's drawn face (PLAN P6.2) on the paper "face" quads parented to the head bones (one per body
    /// variant). Hidden when they haven't drawn one, or when you've turned on "Hide custom drawings" (P6.3).
    /// </summary>
    public class PlayerFace : MonoBehaviour
    {
        [SerializeField] private Renderer[] faces = new Renderer[0];

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private NetworkObject _owner;
        private MaterialPropertyBlock _block;
        private Texture2D _shown;
        private bool _visible = true;

        /// <summary>Is a drawing showing on this player right now (tests)?</summary>
        public bool ShowingDrawing => _visible && _shown != null;
        public Texture2D Shown => _shown;

        private void Awake()
        {
            _owner = GetComponentInParent<NetworkObject>();
            SetVisible(false);
        }

        /// <summary>Show whatever <see cref="Show"/> was given instead of following the registry (gallery tests).</summary>
        public bool Manual { get; set; }

        private void LateUpdate()
        {
            if (Manual)
                return;
            AppearanceRegistry registry = AppearanceRegistry.Instance;
            Texture2D tex = null;
            if (registry != null && _owner != null && _owner.IsSpawned && !FaceStorage.HideCustomDrawings)
                registry.TryGetFace(_owner.OwnerId, out tex);
            Show(tex);
        }

        /// <summary>Put this texture on the face (null = the normal face). Public for the character gallery test.</summary>
        public void Show(Texture2D tex)
        {
            if (tex != _shown)
            {
                _shown = tex;
                _block ??= new MaterialPropertyBlock();
                foreach (Renderer r in faces)
                {
                    if (r == null)
                        continue;
                    r.GetPropertyBlock(_block);
                    if (tex != null)
                        _block.SetTexture(MainTexId, tex);
                    r.SetPropertyBlock(_block);
                }
            }
            SetVisible(tex != null);
        }

        private void SetVisible(bool visible)
        {
            if (_visible == visible)
                return;
            _visible = visible;
            foreach (Renderer r in faces)
            {
                if (r != null)
                    r.enabled = visible;
            }
        }
    }
}
