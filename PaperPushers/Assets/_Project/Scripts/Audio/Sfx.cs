using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.Audio
{
    /// <summary>
    /// Plays sound effects (PLAN P7.3): clips made once from <see cref="SfxSynth"/>, played on a small pool of
    /// AudioSources — 3D at a position, or 2D (stings, fanfare). Counts what played so tests can check feedback.
    /// </summary>
    public static class Sfx
    {
        private const int PoolSize = 24;

        private static readonly Dictionary<SfxId, AudioClip> Clips = new Dictionary<SfxId, AudioClip>();
        private static readonly Dictionary<SfxId, int> Played = new Dictionary<SfxId, int>();
        private static AudioSource[] _pool;
        private static int _next;

        /// <summary>Every client: a sound just played (tests).</summary>
        public static event Action<SfxId> OnPlayed;

        public static int PlayCount(SfxId id) => Played.TryGetValue(id, out int n) ? n : 0;

        /// <summary>A 3D sound at a world position (falls off over <paramref name="range"/> metres).</summary>
        public static void PlayAt(SfxId id, Vector3 position, float volume = 1f, float range = 20f)
        {
            AudioSource s = Next();
            s.transform.position = position;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 1f;
            s.maxDistance = range;
            Play(s, id, volume);
        }

        /// <summary>A 2D sound (UI stings, fanfare).</summary>
        public static void Play2D(SfxId id, float volume = 1f)
        {
            AudioSource s = Next();
            s.spatialBlend = 0f;
            Play(s, id, volume);
        }

        private static void Play(AudioSource s, SfxId id, float volume)
        {
            s.Stop();
            s.clip = Clip(id);
            s.volume = Mathf.Clamp01(volume);
            s.pitch = id == SfxId.Footstep ? UnityEngine.Random.Range(0.9f, 1.1f) : 1f;
            s.Play();
            Played[id] = PlayCount(id) + 1;
            OnPlayed?.Invoke(id);
        }

        public static AudioClip Clip(SfxId id)
        {
            if (!Clips.TryGetValue(id, out AudioClip clip) || clip == null)
            {
                float[] data = SfxSynth.Make(id);
                clip = AudioClip.Create($"Sfx_{id}", data.Length, 1, SfxSynth.SampleRate, false);
                clip.SetData(data, 0);
                Clips[id] = clip;
            }
            return clip;
        }

        private static AudioSource Next()
        {
            if (_pool == null || _pool[0] == null)
            {
                var root = new GameObject("Sfx");
                UnityEngine.Object.DontDestroyOnLoad(root);
                _pool = new AudioSource[PoolSize];
                for (int i = 0; i < PoolSize; i++)
                {
                    var go = new GameObject($"Sfx_{i}");
                    go.transform.SetParent(root.transform, false);
                    _pool[i] = go.AddComponent<AudioSource>();
                    _pool[i].playOnAwake = false;
                    _pool[i].dopplerLevel = 0f;
                }
            }
            AudioSource s = _pool[_next];
            _next = (_next + 1) % _pool.Length;
            return s;
        }
    }
}
