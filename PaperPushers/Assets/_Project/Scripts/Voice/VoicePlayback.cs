using System;
using PaperPushers.Interaction;
using PaperPushers.Platform;
using Steamworks;
using UnityEngine;

namespace PaperPushers.Voice
{
    /// <summary>
    /// Plays one player's voice where their head is (PLAN P5.2): packets → decode → <see cref="VoiceJitterBuffer"/> →
    /// a streaming AudioClip on a 3D AudioSource (linear rolloff to 15 m). A wall between you and them muffles it
    /// (low-pass + quieter). On the PA or on a call with you it switches to 2D at full volume (P5.3).
    /// Also shows the speaking icon over their name tag.
    /// </summary>
    public class VoicePlayback : MonoBehaviour
    {
        [SerializeField] private AudioSource source;
        [SerializeField] private AudioLowPassFilter lowPass;
        [SerializeField] private GameObject speakingIcon;
        [Tooltip("Ignored by the wall check (the speaker's own body).")]
        [SerializeField] private Transform speakerRoot;

        private VoiceJitterBuffer _buffer;
        private float[] _decoded = new float[4096];
        private byte[] _steamPcm = new byte[16 * 1024];
        private float _lastPacketTime = -10f;
        private float _nextWallCheck;
        private bool _wall;
        private readonly RaycastHit[] _hits = new RaycastHit[12];

        private static AudioListener _listener;
        private static float _nextListenerLookup;

        // Set every frame by the speaker's VoiceChat.
        public bool SpeakerOnPa { get; set; }
        public int SpeakerLine { get; set; }
        public int ListenerLine { get; set; }
        /// <summary>The owner's own copy: show the icon while transmitting, never play.</summary>
        public bool LocalTalking { get; set; }
        public bool IsLocal { get; set; }

        // What's happening (tests, bots, UI).
        public int PacketsReceived { get; private set; }
        /// <summary>Audio samples decoded into the jitter buffer (the audio thread may already have played them).</summary>
        public long SamplesDecoded { get; private set; }
        public VoiceRoute Route { get; private set; }
        public bool Muffled => _wall && Route == VoiceRoute.Positional;
        /// <summary>0–1: how loud this speaker is for you right now (route, distance, walls; before your volume).</summary>
        public float Gain { get; private set; }
        public float DistanceToListener { get; private set; }
        public bool Speaking => IsLocal ? LocalTalking : Time.time - _lastPacketTime < 0.3f;
        public VoiceJitterBuffer Buffer => _buffer;

        private void Awake()
        {
            if (source == null)
                source = GetComponent<AudioSource>();
            if (lowPass == null)
                lowPass = GetComponent<AudioLowPassFilter>();
            if (speakingIcon != null)
                speakingIcon.SetActive(false);
        }

        /// <summary>A packet from this speaker arrived. Returns false if it couldn't be played.</summary>
        public bool Feed(byte[] packet)
        {
            if (!VoicePacket.TryRead(packet, out VoiceCodec codec, out bool spurtStart, out ushort sequence, out ArraySegment<byte> payload))
                return false;
            int samples;
            int rate;
            switch (codec)
            {
                case VoiceCodec.MuLaw16k:
                    rate = VoicePacket.MuLawSampleRate;
                    samples = VoicePacket.DecodeMuLaw(payload, _decoded);
                    break;
                case VoiceCodec.Steam:
                    if (!SteamBootstrap.Initialized)
                        return false;
                    rate = (int)SteamUser.GetVoiceOptimalSampleRate();
                    byte[] compressed = new byte[payload.Count];
                    Array.Copy(payload.Array, payload.Offset, compressed, 0, payload.Count);
                    EVoiceResult r = SteamUser.DecompressVoice(compressed, (uint)compressed.Length, _steamPcm, (uint)_steamPcm.Length, out uint written, (uint)rate);
                    if (r == EVoiceResult.k_EVoiceResultBufferTooSmall)
                    {
                        _steamPcm = new byte[_steamPcm.Length * 2];
                        r = SteamUser.DecompressVoice(compressed, (uint)compressed.Length, _steamPcm, (uint)_steamPcm.Length, out written, (uint)rate);
                    }
                    if (r != EVoiceResult.k_EVoiceResultOK)
                        return false;
                    if (_decoded.Length < written / 2)
                        _decoded = new float[written / 2];
                    samples = VoicePacket.DecodePcm16(_steamPcm, (int)written, _decoded);
                    break;
                default:
                    return false;
            }

            EnsureStream(rate);
            _buffer.Push(sequence, spurtStart, _decoded, samples);
            PacketsReceived++;
            SamplesDecoded += samples;
            _lastPacketTime = Time.time;
            return true;
        }

        private void EnsureStream(int rate)
        {
            if (_buffer != null && _buffer.SampleRate == rate)
                return;
            _buffer = new VoiceJitterBuffer(rate);
            if (source == null)
                return;
            // Looping 1 s streaming clip; the audio thread pulls from the jitter buffer.
            source.clip = AudioClip.Create($"Voice_{name}", rate, 1, rate, true, OnAudioRead);
            source.loop = true;
            source.Play();
        }

        private void OnAudioRead(float[] data)
        {
            VoiceJitterBuffer b = _buffer;
            if (b != null)
                b.Read(data, 0, data.Length);
            else
                Array.Clear(data, 0, data.Length);
        }

        private void LateUpdate()
        {
            if (speakingIcon != null && speakingIcon.activeSelf != Speaking)
                speakingIcon.SetActive(Speaking);
            if (IsLocal)
            {
                if (source != null && source.isPlaying)
                    source.Stop();
                return;
            }

            Route = VoiceRules.Route(SpeakerOnPa, SpeakerLine, ListenerLine);
            Transform listener = Listener();
            DistanceToListener = listener != null ? Vector3.Distance(listener.position, transform.position) : 0f;
            if (Route == VoiceRoute.Positional && listener != null && Time.time >= _nextWallCheck)
            {
                _nextWallCheck = Time.time + 0.2f;
                _wall = WallBetween(listener.position, transform.position);
            }
            Gain = VoiceRules.Gain(Route, DistanceToListener, _wall);

            if (source != null)
            {
                bool positional = Route == VoiceRoute.Positional;
                source.spatialBlend = positional ? 1f : 0f;
                source.volume = VoiceSettings.Volume * (Muffled ? VoiceRules.MuffledGain : 1f);
            }
            if (lowPass != null)
                lowPass.cutoffFrequency = Muffled ? VoiceRules.MuffledCutoffHz : VoiceRules.OpenCutoffHz;
        }

        /// <summary>Solid scenery between the listener and the speaker (people and carried items don't count).</summary>
        public bool WallBetween(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float distance = d.magnitude;
            if (distance < 0.05f)
                return false;
            int count = Physics.RaycastNonAlloc(from, d / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = _hits[i].collider;
                if (speakerRoot != null && c.transform.IsChildOf(speakerRoot))
                    continue;
                if (c.GetComponentInParent<Player.PlayerController>() != null || c.GetComponentInParent<NetworkItem>() != null)
                    continue;
                if (c.GetComponentInParent<AI.BossAI>() != null)
                    continue;
                return true;
            }
            return false;
        }

        /// <summary>The active AudioListener (the local player's camera).</summary>
        public static Transform Listener()
        {
            if ((_listener == null || !_listener.isActiveAndEnabled) && Time.unscaledTime >= _nextListenerLookup)
            {
                _nextListenerLookup = Time.unscaledTime + 0.5f;
                _listener = FindAnyObjectByType<AudioListener>();
            }
            return _listener != null && _listener.isActiveAndEnabled ? _listener.transform : null;
        }
    }
}
