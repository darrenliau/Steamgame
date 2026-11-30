using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

namespace PaperPushers.Appearance
{
    /// <summary>
    /// Everyone's drawn faces (PLAN P6.2; ARCHITECTURE §6.7). A client submits its PNG in chunks (≤ 64 KB total); the
    /// host validates it, keeps it, and broadcasts it in chunks; a late joiner gets every stored face when it arrives;
    /// a face is dropped when its player leaves. Each client decodes faces into textures for <see cref="PlayerFace"/>.
    /// Lives on the Match object.
    /// </summary>
    public class AppearanceRegistry : NetworkBehaviour
    {
        private sealed class Face
        {
            public int Version;
            public byte[] Png;
            public Texture2D Texture;
            public uint Hash;
        }

        public static AppearanceRegistry Instance { get; private set; }

        /// <summary>Used instead of the saved face.png when this client joins (bots, tests).</summary>
        public static byte[] LocalFaceOverride { get; set; }

        /// <summary>Every client: a player's face arrived, changed or was removed (client id).</summary>
        public static event Action<int> FaceChanged;

        // Client cache (every client, incl. host).
        private readonly Dictionary<int, Face> _faces = new Dictionary<int, Face>();
        private readonly Dictionary<int, FaceAssembler> _incoming = new Dictionary<int, FaceAssembler>();

        // Host.
        private readonly Dictionary<int, (int version, byte[] png)> _stored = new Dictionary<int, (int, byte[])>();
        private readonly Dictionary<int, FaceAssembler> _submissions = new Dictionary<int, FaceAssembler>();
        private int _nextVersion = 1;
        private int _submissionId;

        public int FaceCount => _faces.Count;
        public IEnumerable<int> ClientsWithFaces => _faces.Keys;
        /// <summary>Host: faces stored for players in the game.</summary>
        public int StoredCount => _stored.Count;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            foreach (Face f in _faces.Values)
                DestroyTexture(f.Texture);
        }

        public bool TryGetFace(int clientId, out Texture2D texture)
        {
            texture = _faces.TryGetValue(clientId, out Face f) ? f.Texture : null;
            return texture != null;
        }

        /// <summary>Hash of the face this client has for a player (0 = none). Bots compare these across windows.</summary>
        public uint FaceHash(int clientId) => _faces.TryGetValue(clientId, out Face f) ? f.Hash : 0u;

        // ------------------------------------------------------------------ lifecycle

        public override void OnStartServer()
        {
            base.OnStartServer();
            NetworkManager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (NetworkManager != null)
                NetworkManager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            _stored.Clear();
            _submissions.Clear();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            byte[] png = LocalFaceOverride;
            if (png == null && FaceStorage.TryLoad(out byte[] saved))
                png = saved;
            if (png != null && png.Length > 0)
                SubmitLocalFace(png);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            foreach (Face f in _faces.Values)
                DestroyTexture(f.Texture);
            _faces.Clear();
            _incoming.Clear();
        }

        /// <summary>Host: a player just got this object (late joiner) — send them every face we have.</summary>
        public override void OnSpawnServer(NetworkConnection connection)
        {
            base.OnSpawnServer(connection);
            foreach (KeyValuePair<int, (int version, byte[] png)> kv in _stored)
                SendFace(kv.Key, kv.Value.version, kv.Value.png, connection);
        }

        private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped)
                return;
            _submissions.Remove(conn.ClientId);
            if (_stored.Remove(conn.ClientId))
                RpcFaceRemoved(conn.ClientId);
        }

        // ------------------------------------------------------------------ submit (owner → host)

        /// <summary>Send your face to everyone (empty = go back to your normal face).</summary>
        public void SubmitLocalFace(byte[] png)
        {
            if (!IsClientInitialized)
                return;
            if (png == null || png.Length == 0)
            {
                RpcClearMine();
                return;
            }
            if (!FaceRules.IsValidFace(png, out string reason))
            {
                Debug.LogWarning($"[Face] Not sending your face: {reason}");
                return;
            }
            int id = ++_submissionId;
            List<byte[]> chunks = FaceRules.Chunk(png);
            for (int i = 0; i < chunks.Count; i++)
                RpcSubmitChunk(id, i, chunks.Count, chunks[i]);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RpcSubmitChunk(int submission, int index, int count, byte[] data, NetworkConnection sender = null)
        {
            if (sender == null)
                return;
            if (!_submissions.TryGetValue(sender.ClientId, out FaceAssembler a))
                _submissions[sender.ClientId] = a = new FaceAssembler();
            byte[] png = a.Add(submission, index, count, data);
            if (png != null)
                ServerStore(sender.ClientId, png);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RpcClearMine(NetworkConnection sender = null)
        {
            if (sender != null && _stored.Remove(sender.ClientId))
                RpcFaceRemoved(sender.ClientId);
        }

        /// <summary>Host: validate and keep a player's face, then send it to everyone. Public for tests.</summary>
        public bool ServerStore(int clientId, byte[] png)
        {
            if (!FaceRules.IsValidFace(png, out string reason))
            {
                Debug.LogWarning($"[Face] Rejected face from client {clientId}: {reason}");
                return false;
            }
            int version = _nextVersion++;
            _stored[clientId] = (version, png);
            Debug.Log($"[Face] Client {clientId} face stored ({png.Length / 1024f:F1} KB) — sending to everyone");
            SendFace(clientId, version, png, null);
            return true;
        }

        private void SendFace(int clientId, int version, byte[] png, NetworkConnection only)
        {
            List<byte[]> chunks = FaceRules.Chunk(png);
            for (int i = 0; i < chunks.Count; i++)
            {
                if (only == null)
                    RpcFaceChunk(clientId, version, i, chunks.Count, chunks[i]);
                else
                    RpcFaceChunkTo(only, clientId, version, i, chunks.Count, chunks[i]);
            }
        }

        // ------------------------------------------------------------------ host → clients

        [ObserversRpc]
        private void RpcFaceChunk(int clientId, int version, int index, int count, byte[] data) => ReceiveChunk(clientId, version, index, count, data);

        [TargetRpc]
        private void RpcFaceChunkTo(NetworkConnection conn, int clientId, int version, int index, int count, byte[] data) =>
            ReceiveChunk(clientId, version, index, count, data);

        [ObserversRpc]
        private void RpcFaceRemoved(int clientId)
        {
            if (_faces.TryGetValue(clientId, out Face f))
            {
                DestroyTexture(f.Texture);
                _faces.Remove(clientId);
                FaceChanged?.Invoke(clientId);
            }
        }

        private void ReceiveChunk(int clientId, int version, int index, int count, byte[] data)
        {
            if (_faces.TryGetValue(clientId, out Face existing) && existing.Version >= version)
                return; // already have this one (e.g. the broadcast and the late-joiner copy)
            if (!_incoming.TryGetValue(clientId, out FaceAssembler a))
                _incoming[clientId] = a = new FaceAssembler();
            byte[] png = a.Add(version, index, count, data);
            if (png == null)
                return;
            Texture2D tex = FaceStorage.Decode(png);
            if (tex == null)
                return;
            if (existing != null)
                DestroyTexture(existing.Texture);
            _faces[clientId] = new Face { Version = version, Png = png, Texture = tex, Hash = FaceRules.Hash(png) };
            FaceChanged?.Invoke(clientId);
        }

        private static void DestroyTexture(Texture2D t)
        {
            if (t != null)
                Destroy(t);
        }
    }
}
