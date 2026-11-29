using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.Platform;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// Networked display name + a per-player body tint so playtesters can tell each other apart
    /// until drawn faces and cosmetics exist (GDD §9).
    /// The owner submits its name; the host sanitises it and syncs it to everyone.
    /// </summary>
    public class PlayerIdentity : NetworkBehaviour
    {
        private const int MaxNameLength = 24;

        private static readonly Color[] Palette =
        {
            new Color(0.95f, 0.45f, 0.40f), // coral
            new Color(0.40f, 0.65f, 0.95f), // sky
            new Color(0.55f, 0.85f, 0.45f), // lime
            new Color(0.98f, 0.80f, 0.35f), // mustard
            new Color(0.75f, 0.55f, 0.95f), // lavender
            new Color(0.35f, 0.85f, 0.80f), // teal
            new Color(0.98f, 0.60f, 0.80f), // pink
            new Color(0.95f, 0.62f, 0.30f), // orange
            new Color(0.70f, 0.70f, 0.72f), // grey
            new Color(0.55f, 0.42f, 0.32f), // brown
        };

        [SerializeField] private TextMesh nameTag;
        [SerializeField] private Renderer[] tintedRenderers = new Renderer[0];

        private readonly SyncVar<string> _displayName = new SyncVar<string>(string.Empty);
        private MaterialPropertyBlock _block;

        public string DisplayName => _displayName.Value;

        private void Awake()
        {
            _displayName.OnChange += OnDisplayNameChanged;
        }

        private void OnDestroy()
        {
            _displayName.OnChange -= OnDisplayNameChanged;
            if (Match.TeamManager.Instance != null)
                Match.TeamManager.Instance.TeamsChanged -= ApplyTint;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyTint();
            if (Match.TeamManager.Instance != null)
                Match.TeamManager.Instance.TeamsChanged += ApplyTint;
            RefreshNameTag();

            if (IsOwner)
            {
                // You don't need to read your own name floating in front of your face.
                if (nameTag != null)
                    nameTag.gameObject.SetActive(false);
                ServerSetName(GetLocalPlayerName());
            }
        }

        [ServerRpc]
        private void ServerSetName(string requested)
        {
            _displayName.Value = Sanitise(requested, Owner.ClientId);
        }

        private void OnDisplayNameChanged(string previous, string next, bool asServer)
        {
            RefreshNameTag();
        }

        private void LateUpdate()
        {
            // Billboard the name tag towards whichever camera is rendering this client.
            if (nameTag == null || !nameTag.gameObject.activeSelf)
                return;
            Camera cam = Camera.main;
            if (cam != null)
                nameTag.transform.rotation = cam.transform.rotation;
        }

        private void RefreshNameTag()
        {
            if (nameTag == null)
                return;
            nameTag.text = string.IsNullOrEmpty(_displayName.Value)
                ? $"Worker #{Owner.ClientId}"
                : _displayName.Value;
        }

        private void ApplyTint()
        {
            int id = Mathf.Max(0, Owner.ClientId);
            Color colour = Palette[id % Palette.Length];
            Match.TeamId team = Match.TeamManager.Instance != null ? Match.TeamManager.Instance.TeamOf(id) : Match.TeamId.None;
            if (team != Match.TeamId.None)
                colour = Match.TeamManager.ColourOf(team); // team colour replaces the per-player tint (P3.2)

            // Human characters: shirt colour + body/skin/hair chosen from the client id.
            CharacterAppearance look = GetComponentInChildren<CharacterAppearance>(true);
            if (look != null)
            {
                look.Apply(id, colour);
                return;
            }

            if (tintedRenderers.Length == 0)
                return;

            _block ??= new MaterialPropertyBlock();
            foreach (Renderer r in tintedRenderers)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_Color", colour);     // Built-in Standard shader
                _block.SetColor("_BaseColor", colour); // URP Lit shader
                r.SetPropertyBlock(_block);
            }
        }

        private static string GetLocalPlayerName()
        {
            string fromArgs = Diagnostics.LaunchArgs.Get("-playername");
            if (!string.IsNullOrWhiteSpace(fromArgs))
                return fromArgs;
            if (SteamBootstrap.Initialized)
                return SteamBootstrap.LocalPersonaName;
            return $"Worker {Random.Range(100, 1000)}";
        }

        private static string Sanitise(string name, int clientId)
        {
            if (string.IsNullOrWhiteSpace(name))
                return $"Worker #{clientId}";
            name = name.Trim().Replace("\n", " ").Replace("\r", " ");
            return name.Length > MaxNameLength ? name.Substring(0, MaxNameLength) : name;
        }
    }
}
