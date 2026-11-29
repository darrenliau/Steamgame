using System;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// Picks how a character looks: which body (male/female), skin tone, hairstyle, and outfit colours.
    /// Outfit colours are fed to the "PaperPushers/Character" shader through a MaterialPropertyBlock.
    /// Players are varied deterministically from their client id (customisation comes in P6/P9).
    /// </summary>
    public class CharacterAppearance : MonoBehaviour
    {
        [Serializable]
        public class BodyVariant
        {
            public GameObject root;
            public Renderer body;
            public Texture lightSkin;
            public Texture darkSkin;
            public GameObject[] hairstyles = Array.Empty<GameObject>();
        }

        [SerializeField] private BodyVariant[] bodies = Array.Empty<BodyVariant>();
        [SerializeField] private Color trousers = new Color(0.17f, 0.19f, 0.25f);
        [SerializeField] private Color shoes = new Color(0.10f, 0.07f, 0.05f);

        private static readonly int ShirtId = Shader.PropertyToID("_ShirtColor");
        private static readonly int TrousersId = Shader.PropertyToID("_TrousersColor");
        private static readonly int ShoeId = Shader.PropertyToID("_ShoeColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private MaterialPropertyBlock _block;

        public int ActiveBody { get; private set; } = -1;

        /// <summary>The body currently shown (first one until <see cref="Apply"/> runs).</summary>
        public BodyVariant ActiveVariant =>
            bodies.Length == 0 ? null : bodies[Mathf.Clamp(ActiveBody < 0 ? 0 : ActiveBody, 0, bodies.Length - 1)];
        public int ActiveHair { get; private set; } = -1;
        public Color Shirt { get; private set; }

        /// <summary>Choose a look from a seed (e.g. client id) and a shirt colour.</summary>
        public void Apply(int seed, Color shirt, bool darkSkin = false, int hair = -1)
        {
            if (bodies.Length == 0)
                return;
            seed = Mathf.Abs(seed);
            int bodyIndex = seed % bodies.Length;
            int hairIndex = hair >= 0 ? hair : seed / bodies.Length;
            ApplyExact(bodyIndex, hairIndex, darkSkin || (seed / 2) % 3 == 1, shirt);
        }

        /// <summary>Set every choice explicitly (Boss, tests).</summary>
        public void ApplyExact(int bodyIndex, int hairIndex, bool darkSkin, Color shirt, Color? trousersColour = null)
        {
            ActiveBody = Mathf.Clamp(bodyIndex, 0, bodies.Length - 1);
            Shirt = shirt;
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i].root != null)
                    bodies[i].root.SetActive(i == ActiveBody);
            }

            BodyVariant b = bodies[ActiveBody];
            ActiveHair = b.hairstyles.Length == 0 ? -1 : Mathf.Abs(hairIndex) % b.hairstyles.Length;
            for (int i = 0; i < b.hairstyles.Length; i++)
            {
                if (b.hairstyles[i] != null)
                    b.hairstyles[i].SetActive(i == ActiveHair);
            }

            if (b.body == null)
                return;
            _block ??= new MaterialPropertyBlock();
            b.body.GetPropertyBlock(_block);
            _block.SetColor(ShirtId, shirt);
            _block.SetColor(TrousersId, trousersColour ?? trousers);
            _block.SetColor(ShoeId, shoes);
            Texture skin = darkSkin ? b.darkSkin : b.lightSkin;
            if (skin != null)
                _block.SetTexture(MainTexId, skin);
            b.body.SetPropertyBlock(_block);
        }
    }
}
