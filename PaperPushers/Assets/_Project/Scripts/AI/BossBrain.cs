using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>ARCHITECTURE §6.4. Values are synced; only append.</summary>
    public enum BossState
    {
        /// <summary>Outside a shift: at his desk, on the phone.</summary>
        Idle = 0,
        Patrol = 1,
        /// <summary>Going to look at a noise / snitch tip / something half-seen, then looking around.</summary>
        Investigate = 2,
        /// <summary>Saw someone slacking: heading straight for them.</summary>
        Confront = 3,
        /// <summary>Caught someone: "SEE ME IN MY OFFICE".</summary>
        Lecture = 4,
        /// <summary>Fire alarm / phone call: off somewhere else, not looking.</summary>
        Distracted = 5,
    }

    /// <summary>Someone slacking that the Boss can see this tick.</summary>
    public readonly struct BossSighting
    {
        public readonly int ClientId;
        public readonly Vector3 Position;
        /// <summary>0.25 (far) … 1 (close): scales how fast suspicion rises.</summary>
        public readonly float Visibility;

        public BossSighting(int clientId, Vector3 position, float visibility)
        {
            ClientId = clientId;
            Position = position;
            Visibility = visibility;
        }
    }

    /// <summary>What the Boss knows about the player he's confronting.</summary>
    public readonly struct BossTargetStatus
    {
        public readonly bool Exists;
        public readonly Vector3 Position;
        /// <summary>Still doing something forbidden (whether or not he can see it right now).</summary>
        public readonly bool Suspicious;
        /// <summary>Looking Busy — the Boss ignores them.</summary>
        public readonly bool Busy;

        public BossTargetStatus(bool exists, Vector3 position, bool suspicious, bool busy)
        {
            Exists = exists;
            Position = position;
            Suspicious = suspicious;
            Busy = busy;
        }

        public static BossTargetStatus Gone => new BossTargetStatus(false, Vector3.zero, false, false);
    }

    /// <summary>
    /// The Boss's decisions as plain C# (no Unity callbacks, no networking) so every transition is unit-tested.
    /// <see cref="BossAI"/> feeds it what he sees/hears each tick and moves the NavMeshAgent to <see cref="Destination"/>.
    /// </summary>
    public sealed class BossBrain
    {
        private readonly BossProfile _p;
        private readonly Vector3[] _waypoints;
        private readonly Vector3 _home;

        private float _time;              // seconds since creation (brain-local clock)
        private float _stateTime;         // seconds in the current state
        private float _arrivedTime;       // seconds since arriving at the current destination (-1 = not there)
        private float _lastEvidence;      // _time when the confront target was last seen slacking
        private Vector3 _lastSeen;
        private float _investigateLoudness;
        private float _distractSeconds;

        public BossState State { get; private set; } = BossState.Idle;
        public Vector3 Destination { get; private set; }
        /// <summary>Hurrying (snitch tip) — BossAI picks the speed from this and the state.</summary>
        public bool Hurrying { get; private set; }
        public float Suspicion { get; private set; }
        /// <summary>Client id he's confronting / lecturing (-1 = nobody).</summary>
        public int Target { get; private set; } = -1;
        public int WaypointIndex { get; private set; }
        /// <summary>Standing still and scanning (at a waypoint, or after investigating).</summary>
        public bool LookingAround => _arrivedTime >= 0f && (State == BossState.Patrol || State == BossState.Investigate);

        /// <summary>Patrols and notices things but never confronts or catches (bot runs, tutorials).</summary>
        public bool Passive { get; set; }
        /// <summary>0 at 09:00 → 1 at 17:00 (set every tick by BossAI).</summary>
        public float Escalation { get; set; }

        /// <summary>He reached someone he was confronting: apply the penalty (client id).</summary>
        public event Action<int> Caught;
        public event Action<BossState> StateChanged;

        public BossBrain(BossProfile profile, IReadOnlyList<Vector3> waypoints, Vector3 home)
        {
            _p = profile != null ? profile : ScriptableObject.CreateInstance<BossProfile>();
            _waypoints = waypoints != null ? new List<Vector3>(waypoints).ToArray() : Array.Empty<Vector3>();
            _home = home;
            Destination = home;
        }

        // ------------------------------------------------------------------ inputs

        /// <summary>Shift running (Briefing/Shift) → patrol; otherwise back to his desk.</summary>
        public void SetActive(bool active)
        {
            if (!active)
            {
                Suspicion = 0f;
                Target = -1;
                Enter(BossState.Idle, _home);
            }
            else if (State == BossState.Idle)
            {
                Enter(BossState.Patrol, CurrentWaypoint());
            }
        }

        /// <summary>A noise reached him at <paramref name="heard"/> loudness (after distance and walls).</summary>
        public void Hear(Vector3 position, float heard)
        {
            if (State == BossState.Idle || State == BossState.Confront || State == BossState.Lecture || State == BossState.Distracted)
                return;
            if (heard < _p.investigateThreshold)
                return;
            Suspicion = Mathf.Max(Suspicion, Mathf.Min(_p.noiseSuspicionCap, Suspicion + heard * _p.noiseSuspicion));
            // Already checking out something at least as loud: carry on.
            if (State == BossState.Investigate && heard < _investigateLoudness * 0.8f && !BossRules.Near(position, Destination, 3f))
                return;
            Investigate(position, heard, hurry: false);
        }

        /// <summary>A snitch tip: hurry over and look.</summary>
        public void Tip(Vector3 position)
        {
            if (State == BossState.Idle || State == BossState.Confront || State == BossState.Lecture || State == BossState.Distracted)
                return;
            Investigate(position, 1f, hurry: true);
        }

        /// <summary>Fire alarm / phone: go there and stay for <paramref name="seconds"/> after arriving. Interrupts a chase.</summary>
        public void Distract(Vector3 position, float seconds)
        {
            if (State == BossState.Idle || State == BossState.Lecture)
                return;
            Target = -1;
            _distractSeconds = seconds;
            Enter(BossState.Distracted, position);
        }

        // ------------------------------------------------------------------ tick

        /// <param name="position">Where he is now.</param>
        /// <param name="arrived">He has reached <see cref="Destination"/> (or as close as the navmesh allows).</param>
        /// <param name="sightings">Slacking players he can see right now (none while distracted).</param>
        /// <param name="target">Looks up a player by client id (for the one he's confronting).</param>
        public void Tick(float dt, Vector3 position, bool arrived, IReadOnlyList<BossSighting> sightings, Func<int, BossTargetStatus> target)
        {
            _time += dt;
            _stateTime += dt;
            arrived = arrived || BossRules.Near(position, Destination, _p.arriveRadius);
            if (arrived && _arrivedTime < 0f)
                _arrivedTime = 0f;
            else if (arrived)
                _arrivedTime += dt;
            else
                _arrivedTime = -1f;

            switch (State)
            {
                case BossState.Idle:
                    Destination = _home;
                    break;

                case BossState.Patrol:
                case BossState.Investigate:
                    if (Watch(dt, sightings))
                        break;
                    if (State == BossState.Patrol)
                        TickPatrol();
                    else
                        TickInvestigate();
                    break;

                case BossState.Confront:
                    TickConfront(position, target);
                    break;

                case BossState.Lecture:
                    if (_stateTime >= _p.lectureSeconds)
                    {
                        Suspicion = 0f;
                        Target = -1;
                        Enter(BossState.Patrol, CurrentWaypoint());
                    }
                    break;

                case BossState.Distracted:
                    Suspicion = BossRules.StepSuspicion(Suspicion, 0f, 0f, _p.suspicionDecay, dt);
                    if (_arrivedTime >= _distractSeconds || _stateTime >= _distractSeconds + 30f)
                        Enter(BossState.Patrol, CurrentWaypoint());
                    break;
            }
        }

        /// <summary>Patrol/Investigate: fill or drain the meter; full → confront. Returns true if the state changed.</summary>
        private bool Watch(float dt, IReadOnlyList<BossSighting> sightings)
        {
            BossSighting best = default;
            bool seen = false;
            if (sightings != null)
            {
                foreach (BossSighting s in sightings)
                {
                    if (!seen || s.Visibility > best.Visibility)
                    {
                        best = s;
                        seen = true;
                    }
                }
            }

            float gain = _p.Escalated(_p.suspicionGain, _p.suspicionGainAt5pm, Escalation) * (State == BossState.Investigate ? 1.5f : 1f);
            Suspicion = BossRules.StepSuspicion(Suspicion, seen ? best.Visibility : 0f, gain, _p.suspicionDecay, dt);
            if (!seen || Suspicion < 1f)
                return false;

            if (Passive)
            {
                // Notices, but never confronts: walks over for a look instead (and moves on after looking).
                if (State == BossState.Investigate && BossRules.Near(Destination, best.Position, 2f))
                    return false;
                Investigate(best.Position, 1f, hurry: false);
                return true;
            }
            Target = best.ClientId;
            _lastEvidence = _time;
            _lastSeen = best.Position;
            Hurrying = true;
            Enter(BossState.Confront, best.Position);
            return true;
        }

        private void TickPatrol()
        {
            if (_waypoints.Length == 0)
            {
                Destination = _home;
                return;
            }
            float dwell = _p.Escalated(_p.waypointDwell, _p.waypointDwellAt5pm, Escalation);
            if (_arrivedTime >= dwell)
            {
                WaypointIndex = (WaypointIndex + 1) % _waypoints.Length;
                Destination = _waypoints[WaypointIndex];
                _arrivedTime = -1f;
            }
        }

        private void TickInvestigate()
        {
            if (_arrivedTime >= _p.investigateLookSeconds || _stateTime >= _p.investigateTimeout)
                Enter(BossState.Patrol, CurrentWaypoint());
        }

        private void TickConfront(Vector3 position, Func<int, BossTargetStatus> target)
        {
            BossTargetStatus t = target != null ? target(Target) : BossTargetStatus.Gone;
            if (!t.Exists)
            {
                Target = -1;
                Enter(BossState.Patrol, CurrentWaypoint());
                return;
            }
            if (t.Busy)
            {
                // "Ah, working hard. Good." He leaves them alone — but stays a little suspicious.
                Target = -1;
                Suspicion = Mathf.Min(Suspicion, 0.6f);
                Enter(BossState.Patrol, CurrentWaypoint());
                return;
            }
            if (t.Suspicious)
            {
                _lastEvidence = _time;
                _lastSeen = t.Position;
            }
            bool evidence = _time - _lastEvidence <= _p.evidenceGrace;
            if (!evidence || _stateTime >= _p.confrontTimeout)
            {
                // Lost them: check where he last saw them.
                Target = -1;
                Suspicion = Mathf.Min(Suspicion, 0.7f);
                Investigate(_lastSeen, 1f, hurry: false);
                return;
            }

            Destination = t.Position;
            if (BossRules.Near(position, t.Position, _p.catchRange))
            {
                int caught = Target;
                Enter(BossState.Lecture, position);
                Caught?.Invoke(caught);
            }
        }

        // ------------------------------------------------------------------ helpers

        private void Investigate(Vector3 position, float loudness, bool hurry)
        {
            _investigateLoudness = loudness;
            Enter(BossState.Investigate, position);
            Hurrying = hurry;
        }

        private Vector3 CurrentWaypoint() => _waypoints.Length > 0 ? _waypoints[WaypointIndex % _waypoints.Length] : _home;

        private void Enter(BossState state, Vector3 destination)
        {
            bool changed = State != state;
            State = state;
            Destination = destination;
            Hurrying = state == BossState.Confront;
            _stateTime = 0f;
            _arrivedTime = -1f;
            if (changed)
                StateChanged?.Invoke(state);
        }
    }
}
