using System.Collections.Generic;
using PaperPushers.Interaction;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>What a player is up to, as far as the Boss is concerned (host only).</summary>
    public readonly struct SuspectStatus
    {
        public readonly bool Suspicious;
        public readonly bool Busy;
        /// <summary>For the "caught" banner: "Power Nap", "holding the Fish", "in the Boss's office".</summary>
        public readonly string Reason;
        /// <summary>The forbidden task they're doing (its points are what they lose), or null.</summary>
        public readonly TaskDefinition Task;

        public SuspectStatus(bool suspicious, bool busy, string reason, TaskDefinition task)
        {
            Suspicious = suspicious;
            Busy = busy;
            Reason = reason;
            Task = task;
        }
    }

    /// <summary>
    /// The Boss's eyes and ears (PLAN P4.2, host only): who's slacking, who he can actually see (vision cone + line of
    /// sight), and how many walls are between him and a noise. The maths is in <see cref="BossRules"/>.
    /// </summary>
    public class BossPerception : MonoBehaviour
    {
        private readonly List<PlayerController> _players = new List<PlayerController>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private float _nextRefresh;

        public IReadOnlyList<PlayerController> Players => _players;

        /// <summary>Is this player slacking (forbidden task / contraband / forbidden zone), and are they Looking Busy?</summary>
        public static SuspectStatus Evaluate(PlayerController player)
        {
            if (player == null)
                return default;
            var discipline = player.GetComponent<PlayerDiscipline>();
            if (discipline != null && discipline.ServerImmune)
                return new SuspectStatus(false, false, string.Empty, null); // just lectured / back from HR

            var lookBusy = player.GetComponent<LookBusy>();
            bool busy = lookBusy != null && lookBusy.Active;

            TaskDefinition task = null;
            var interactor = player.GetComponent<Interactor>();
            if (interactor != null && interactor.ServerHoldTarget is TaskStation station)
            {
                TaskDefinition def = station.CurrentTaskDefinition;
                if (def != null && def.IsForbidden)
                    task = def;
            }

            var carry = player.GetComponent<CarrySystem>();
            ItemDefinition item = carry != null && carry.IsCarrying && carry.Held != null ? carry.Held.Definition : null;
            bool contraband = item != null && item.Has(ItemFlags.Contraband);

            ForbiddenZone zone = ForbiddenZone.At(player.transform.position);

            bool suspicious = BossRules.IsSuspicious(task != null, contraband, zone != null, busy);
            string reason = task != null ? task.DisplayName
                : contraband ? $"holding the {item.DisplayName}"
                : zone != null ? $"in the {zone.Label}"
                : string.Empty;
            return new SuspectStatus(suspicious, busy, reason, task);
        }

        /// <summary>
        /// Evaluate every player into <paramref name="statuses"/>; if <paramref name="sightings"/> isn't null, add the
        /// slackers he can see from where he stands.
        /// </summary>
        public void Look(BossProfile profile, float escalation, List<BossSighting> sightings, Dictionary<int, SuspectStatus> statuses)
        {
            RefreshPlayers();
            Vector3 eye = transform.position + Vector3.up * profile.eyeHeight;
            float range = profile.Escalated(profile.visionRange, profile.visionRangeAt5pm, escalation);
            foreach (PlayerController p in _players)
            {
                if (p == null || !p.IsSpawned)
                    continue;
                SuspectStatus status = Evaluate(p);
                statuses[p.OwnerId] = status;
                if (sightings == null || !status.Suspicious)
                    continue;

                PlayerPose pose = p.GetComponent<PlayerPose>();
                float height = pose != null && pose.Pose == PoseType.Sleeping ? 0.4f : 1.1f;
                Vector3 target = p.transform.position + Vector3.up * height;
                if (!BossRules.InVisionCone(eye, transform.forward, target, profile.visionAngle, range, profile.nearSense))
                    continue;
                if (!LineOfSight(eye, target, p.transform))
                    continue;
                float distance = Vector3.Distance(new Vector3(eye.x, 0f, eye.z), new Vector3(target.x, 0f, target.z));
                sightings.Add(new BossSighting(p.OwnerId, p.transform.position, BossRules.Visibility(distance, range)));
            }
        }

        public PlayerController Find(int clientId)
        {
            RefreshPlayers();
            foreach (PlayerController p in _players)
            {
                if (p != null && p.IsSpawned && p.OwnerId == clientId)
                    return p;
            }
            return null;
        }

        /// <summary>Walls (anything solid and tall) between two points, measured at ear height.</summary>
        public int WallsBetween(Vector3 from, Vector3 to, float earHeight)
        {
            Vector3 a = new Vector3(from.x, earHeight, from.z);
            Vector3 b = new Vector3(to.x, earHeight, to.z);
            Vector3 d = b - a;
            float distance = d.magnitude;
            if (distance < 0.01f)
                return 0;
            int count = Physics.RaycastNonAlloc(a, d / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            int walls = 0;
            for (int i = 0; i < count; i++)
            {
                if (Ignored(_hits[i].collider, null))
                    continue;
                walls++;
            }
            return walls;
        }

        private bool LineOfSight(Vector3 eye, Vector3 target, Transform player)
        {
            Vector3 d = target - eye;
            float distance = d.magnitude;
            if (distance < 0.01f)
                return true;
            int count = Physics.RaycastNonAlloc(eye, d / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!Ignored(_hits[i].collider, player))
                    return false;
            }
            return true;
        }

        /// <summary>The Boss himself, the player he's looking at, other players, and carried items never block.</summary>
        private bool Ignored(Collider c, Transform player)
        {
            Transform t = c.transform;
            if (t.IsChildOf(transform) || (player != null && t.IsChildOf(player)))
                return true;
            if (c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<NetworkItem>() != null)
                return true;
            return false;
        }

        private void RefreshPlayers()
        {
            if (Time.time < _nextRefresh && !_players.Contains(null))
                return;
            _nextRefresh = Time.time + 0.5f;
            _players.Clear();
            _players.AddRange(Object.FindObjectsByType<PlayerController>());
        }
    }
}
