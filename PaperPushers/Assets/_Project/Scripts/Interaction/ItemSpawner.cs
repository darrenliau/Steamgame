using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// Produces items (P2.2): the fridge hands you a fish when you press E (OnUse), reception receives a pizza
    /// delivery every so often (Timed), the red stapler is just there from the start (AtStart).
    /// Host-only spawning; the live count is synced so clients can show the right prompt.
    /// </summary>
    public class ItemSpawner : NetworkBehaviour, IInteractable
    {
        public enum SpawnMode { OnUse, Timed, AtStart }

        [SerializeField] private SpawnMode mode = SpawnMode.OnUse;
        [SerializeField] private NetworkItem itemPrefab;
        [Tooltip("Where items appear (Timed/AtStart). OnUse items go straight into your hands.")]
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private int maxAlive = 1;
        [Tooltip("Items spawned here belong to this team (each team's red stapler, P7.1).")]
        [SerializeField] private Match.TeamId team = Match.TeamId.None;
        [SerializeField] private float interval = 20f;
        [SerializeField] private string verb = "Take";

        private readonly SyncVar<int> _alive = new SyncVar<int>(0);
        private readonly List<NetworkItem> _spawned = new List<NetworkItem>();
        private float _nextSpawn;

        public InteractionKind Kind => InteractionKind.Press;
        public int Alive => _alive.Value;
        public NetworkItem ItemPrefab => itemPrefab;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _nextSpawn = Time.time + 2f;
            if (mode == SpawnMode.AtStart)
            {
                for (int i = 0; i < maxAlive; i++)
                    ServerSpawn();
            }
        }

        private void Update()
        {
            if (!IsServerInitialized)
                return;
            Prune();
            if (mode == SpawnMode.Timed && _alive.Value < maxAlive && Time.time >= _nextSpawn)
            {
                ServerSpawn();
                _nextSpawn = Time.time + interval;
            }
        }

        // ------------------------------------------------------------------ IInteractable (OnUse)

        public bool CanInteract(Interactor who)
        {
            if (mode != SpawnMode.OnUse || itemPrefab == null || _alive.Value >= maxAlive)
                return false;
            CarrySystem c = who != null ? who.GetComponent<CarrySystem>() : null;
            return c != null && c.Held == null;
        }

        public string GetPrompt(Interactor who) =>
            $"{verb} {(itemPrefab != null && itemPrefab.Definition != null ? itemPrefab.Definition.DisplayName : "item")}";

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who)
        {
            CarrySystem carrier = who.GetComponent<CarrySystem>();
            if (carrier == null || carrier.Held != null)
                return;
            NetworkItem item = ServerSpawn(carrier.HandSocket.position, carrier.HandSocket.rotation);
            if (item != null)
                carrier.ServerTryPickUp(item);
        }

        public void ServerHoldBegin(Interactor who) { }
        public void ServerHoldTick(Interactor who, float deltaTime) { }
        public void ServerHoldEnd(Interactor who) { }

        // ------------------------------------------------------------------ host

        private NetworkItem ServerSpawn() =>
            ServerSpawn(spawnPoint != null ? spawnPoint.position : transform.position + Vector3.up,
                        spawnPoint != null ? spawnPoint.rotation : transform.rotation);

        private NetworkItem ServerSpawn(Vector3 position, Quaternion rotation)
        {
            if (itemPrefab == null || _alive.Value >= maxAlive)
                return null;
            NetworkItem item = Instantiate(itemPrefab, position, rotation);
            Spawn(item.gameObject);
            if (team != Match.TeamId.None)
                item.ServerSetHomeTeam(team);
            _spawned.Add(item);
            _alive.Value = _spawned.Count;
            Debug.Log($"[Items] {name} spawned {item.DisplayName} ({_alive.Value}/{maxAlive})");
            return item;
        }

        private void Prune()
        {
            int before = _spawned.Count;
            _spawned.RemoveAll(i => i == null || !i.IsSpawned);
            if (_spawned.Count != before)
                _alive.Value = _spawned.Count;
        }
    }
}
