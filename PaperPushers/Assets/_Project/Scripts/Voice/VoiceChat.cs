using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Voice
{
    /// <summary>
    /// Proximity voice for one player (PLAN P5.1–P5.3; ARCHITECTURE §6.8). The owner records (push-to-talk, or open
    /// mic) and sends compressed packets to the host on the unreliable channel; the host relays them to everyone else;
    /// each receiver plays them through this player's <see cref="VoicePlayback"/>. The host also marks who is on the
    /// PA or on a desk-phone line (synced), which changes how everyone hears them.
    /// </summary>
    public class VoiceChat : NetworkBehaviour
    {
        [SerializeField] private VoicePlayback playback;

        private readonly SyncVar<bool> _onPa = new SyncVar<bool>(false);
        private readonly SyncVar<int> _line = new SyncVar<int>(0);

        /// <summary>Replaces the microphone (tests and bots: a test tone). Read when the local player spawns.</summary>
        public static Func<IVoiceSource> SourceOverride { get; set; }

        /// <summary>The local player's voice (null until spawned).</summary>
        public static VoiceChat Local { get; private set; }

        /// <summary>Owner: a heads-up for the HUD ("Voice chat needs Steam").</summary>
        public static event Action<string> Notice;

        /// <summary>Every client: a packet from this player was played (bots count them).</summary>
        public static event Action<VoiceChat> Heard;

        private IVoiceSource _source;
        private bool _transmitting;
        private bool _spurtStart;
        private ushort _sequence;

        public VoicePlayback Playback => playback;
        public bool OnPa => _onPa.Value;
        public int Line => _line.Value;
        /// <summary>Owner: is sending voice right now.</summary>
        public bool Transmitting => _transmitting;
        /// <summary>Owner: can send voice at all (Steam running, or a test source).</summary>
        public bool HasVoice => _source != null;
        public int PacketsSent { get; private set; }
        /// <summary>Host: packets relayed for this player.</summary>
        public int PacketsRelayed { get; private set; }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (playback != null)
                playback.IsLocal = IsOwner;
            if (!IsOwner)
                return;
            Local = this;
            _source = SourceOverride != null ? SourceOverride() : SteamVoiceSource.Available ? new SteamVoiceSource() : null;
            Debug.Log(_source != null ? $"[Voice] Ready ({_source.Codec})" : "[Voice] Off: voice chat needs Steam");
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (Local == this)
            {
                _source?.StopRecording();
                Local = null;
            }
        }

        private void Update()
        {
            if (playback != null)
            {
                playback.SpeakerOnPa = _onPa.Value;
                playback.SpeakerLine = _line.Value;
                playback.ListenerLine = Local != null ? Local.Line : 0;
                playback.LocalTalking = _transmitting;
            }
            if (IsOwner)
                OwnerUpdate();
        }

        private void OwnerUpdate()
        {
            bool frozenInHr = GetComponent<PlayerDiscipline>() is PlayerDiscipline d && d.InHr && !_onPa.Value;
            bool want = (VoiceSettings.OpenMic || PlayerInputReader.TalkHeld) && !frozenInHr;
            if (_source == null)
            {
                if (PlayerInputReader.TalkPressed)
                    Notice?.Invoke("Voice chat needs Steam — this is a local game");
                return;
            }

            if (want && !_transmitting)
            {
                _source.StartRecording();
                _transmitting = true;
                _spurtStart = true;
            }
            else if (!want && _transmitting)
            {
                _source.StopRecording();
                _transmitting = false;
            }

            // Keep draining after release: Steam hands over the tail end of what you said.
            int guard = 0;
            while (guard++ < 16 && _source.TryRead(out byte[] payload, out int length))
            {
                if (length <= 0)
                    continue;
                byte[] packet = VoicePacket.Write(_source.Codec, _spurtStart, _sequence++, payload, length);
                _spurtStart = false;
                RpcSendVoice(packet);
                PacketsSent++;
            }
        }

        // ------------------------------------------------------------------ relay

        [ServerRpc]
        private void RpcSendVoice(byte[] packet, Channel channel = Channel.Unreliable)
        {
            if (packet == null || packet.Length < VoicePacket.HeaderSize || packet.Length > VoicePacket.MaxPacketBytes)
                return;
            PacketsRelayed++;
            RpcVoice(packet);
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void RpcVoice(byte[] packet, Channel channel = Channel.Unreliable) => Receive(packet);

        /// <summary>A packet from this player reached us. Public for tests.</summary>
        public void Receive(byte[] packet)
        {
            if (IsOwner || playback == null || VoiceSettings.IsMuted(OwnerId))
                return;
            if (playback.Feed(packet))
                Heard?.Invoke(this);
        }

        // ------------------------------------------------------------------ host: PA and phones (P5.3)

        public void ServerSetPa(bool on)
        {
            if (_onPa.Value != on)
                _onPa.Value = on;
        }

        public void ServerSetLine(int line)
        {
            if (_line.Value != line)
                _line.Value = line;
        }
    }
}
