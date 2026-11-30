using System;
using PaperPushers.Platform;
using Steamworks;
using UnityEngine;

namespace PaperPushers.Voice
{
    /// <summary>Where the local player's voice comes from (PLAN P5.1).</summary>
    public interface IVoiceSource
    {
        VoiceCodec Codec { get; }
        void StartRecording();
        void StopRecording();
        /// <summary>Next compressed chunk, if any (call until false each frame).</summary>
        bool TryRead(out byte[] payload, out int length);
    }

    /// <summary>
    /// The real microphone, via Steam Voice (compressed by Steam, with its own voice-activity detection).
    /// Only exists when Steam is running — local Tugboat games have no voice (PLAN P5 note).
    /// </summary>
    public sealed class SteamVoiceSource : IVoiceSource
    {
        private readonly byte[] _buffer = new byte[8 * 1024];
        private bool _recording;

        public VoiceCodec Codec => VoiceCodec.Steam;

        public static bool Available => SteamBootstrap.Initialized;

        public void StartRecording()
        {
            if (_recording || !Available)
                return;
            SteamUser.StartVoiceRecording();
            _recording = true;
        }

        public void StopRecording()
        {
            if (!_recording || !Available)
                return;
            SteamUser.StopVoiceRecording(); // Steam still hands over the last bit for a moment
            _recording = false;
        }

        public bool TryRead(out byte[] payload, out int length)
        {
            payload = _buffer;
            length = 0;
            if (!Available)
                return false;
            if (SteamUser.GetAvailableVoice(out uint available) != EVoiceResult.k_EVoiceResultOK || available == 0)
                return false;
            uint max = (uint)Math.Min(_buffer.Length, VoicePacket.MaxPacketBytes - VoicePacket.HeaderSize);
            if (SteamUser.GetVoice(true, _buffer, max, out uint written) != EVoiceResult.k_EVoiceResultOK || written == 0)
                return false;
            length = (int)written;
            return true;
        }
    }

    /// <summary>
    /// A steady test tone instead of a microphone (tests and bots): 20 ms µ-law packets, produced in real time so
    /// the network and jitter buffer see a realistic stream.
    /// </summary>
    public sealed class ToneVoiceSource : IVoiceSource
    {
        public const int PacketSamples = VoicePacket.MuLawSampleRate / 50; // 20 ms

        private readonly float _frequency;
        private readonly float _amplitude;
        private readonly float[] _samples = new float[PacketSamples];
        private readonly byte[] _encoded = new byte[PacketSamples];
        private bool _recording;
        private double _clock;   // seconds of audio produced
        private double _started; // realtime when recording started
        private long _phase;

        public ToneVoiceSource(float frequency = 440f, float amplitude = 0.3f)
        {
            _frequency = frequency;
            _amplitude = amplitude;
        }

        public VoiceCodec Codec => VoiceCodec.MuLaw16k;

        public void StartRecording()
        {
            if (_recording)
                return;
            _recording = true;
            _started = Time.realtimeSinceStartupAsDouble;
            _clock = 0;
        }

        public void StopRecording() => _recording = false;

        public bool TryRead(out byte[] payload, out int length)
        {
            payload = _encoded;
            length = 0;
            if (!_recording)
                return false;
            double elapsed = Time.realtimeSinceStartupAsDouble - _started;
            if (elapsed - _clock < PacketSamples / (double)VoicePacket.MuLawSampleRate)
                return false;
            if (elapsed - _clock > 0.25)
                _clock = elapsed - 0.25; // don't burst more than 250 ms after a hitch
            for (int i = 0; i < PacketSamples; i++, _phase++)
                _samples[i] = _amplitude * Mathf.Sin(2f * Mathf.PI * _frequency * _phase / VoicePacket.MuLawSampleRate);
            VoicePacket.EncodeMuLaw(_samples, PacketSamples, _encoded);
            _clock += PacketSamples / (double)VoicePacket.MuLawSampleRate;
            length = PacketSamples;
            return true;
        }
    }

    /// <summary>Player voice settings (PlayerPrefs; the settings screen in P7.2 will show them too).</summary>
    public static class VoiceSettings
    {
        private const string VolumePref = "pp.voiceVolume";
        private const string OpenMicPref = "pp.voiceOpenMic";
        private const string KeyPref = "pp.voicePttKey";

        /// <summary>Keys you can pick for push-to-talk.</summary>
        public static readonly KeyCode[] PushToTalkKeys = { KeyCode.T, KeyCode.B, KeyCode.G, KeyCode.CapsLock };

        private static readonly System.Collections.Generic.HashSet<int> Muted = new System.Collections.Generic.HashSet<int>();

        public static float Volume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePref, 1f));
            set => PlayerPrefs.SetFloat(VolumePref, Mathf.Clamp01(value));
        }

        /// <summary>Always transmit (Steam's voice detection decides when you're talking) instead of push-to-talk.</summary>
        public static bool OpenMic
        {
            get => PlayerPrefs.GetInt(OpenMicPref, 0) == 1;
            set => PlayerPrefs.SetInt(OpenMicPref, value ? 1 : 0);
        }

        public static KeyCode PushToTalkKey
        {
            get
            {
                var k = (KeyCode)PlayerPrefs.GetInt(KeyPref, (int)KeyCode.T);
                return Array.IndexOf(PushToTalkKeys, k) >= 0 ? k : KeyCode.T;
            }
            set => PlayerPrefs.SetInt(KeyPref, (int)value);
        }

        /// <summary>Mute a player for this session (by client id).</summary>
        public static bool IsMuted(int clientId) => Muted.Contains(clientId);

        public static void SetMuted(int clientId, bool muted)
        {
            if (muted)
                Muted.Add(clientId);
            else
                Muted.Remove(clientId);
        }
    }
}
