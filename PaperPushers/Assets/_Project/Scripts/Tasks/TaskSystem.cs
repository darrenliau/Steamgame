using System;
using System.Collections.Generic;
using PaperPushers.AI;
using UnityEngine;

namespace PaperPushers.Tasks
{
    /// <summary>
    /// Host-side task runtime (ARCHITECTURE.md §6.2). Stations report "these players worked on me for Δt";
    /// the TaskSystem creates/advances <see cref="TaskInstance"/>s and raises events. Lives on the
    /// NetworkManager object; only does work while hosting.
    ///
    /// For now tasks come from <see cref="availableTasks"/>; the game mode's ITaskSource (P3.4) replaces that.
    /// </summary>
    public class TaskSystem : MonoBehaviour
    {
        [Tooltip("Tasks that can be started at a matching station (until game modes hand out tasks in P3).")]
        [SerializeField] private TaskDefinition[] availableTasks = Array.Empty<TaskDefinition>();
        [SerializeField] private float graceSeconds = 3f;
        [SerializeField] private float decayPerSecond = 1f;

        public static TaskSystem Instance { get; private set; }

        /// <summary>Host: a task instance was created at a station.</summary>
        public event Action<TaskInstance> TaskStarted;
        /// <summary>Host: fired exactly once per instance, with the contributing client ids.</summary>
        public event Action<TaskInstance, IReadOnlyList<int>> TaskCompleted;

        private readonly List<TaskInstance> _active = new List<TaskInstance>();
        private readonly Dictionary<TaskStation, TaskInstance> _bound = new Dictionary<TaskStation, TaskInstance>();

        public IReadOnlyList<TaskInstance> ActiveTasks => _active;
        public IReadOnlyList<TaskDefinition> AvailableTasks => availableTasks;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("[Tasks] Duplicate TaskSystem — destroying this one.");
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>The task a player would start (or continue) at a station of this type. Works on clients too.</summary>
        public TaskDefinition FindTaskFor(StationType type)
        {
            foreach (TaskDefinition def in availableTasks)
            {
                if (def != null && def.Steps.Count > 0 && def.Steps[0].Station == type)
                    return def;
            }
            return null;
        }

        public TaskInstance InstanceAt(TaskStation station) =>
            _bound.TryGetValue(station, out TaskInstance t) ? t : null;

        // ------------------------------------------------------------------ host API used by stations

        internal void ServerWork(TaskStation station, IReadOnlyCollection<int> workers, float dt)
        {
            TaskInstance task = ResolveInstance(station);
            if (task == null)
                return;

            WorkResult result = task.Work(workers, dt);
            if (result == WorkResult.Progressed)
                EmitNoise(task, station, workers, dt);

            switch (result)
            {
                case WorkResult.TaskCompleted:
                    Complete(task, station);
                    break;
                case WorkResult.StepCompleted:
                    // The next step may need a different station: release this one.
                    Unbind(station);
                    station.ServerShow(null, 0f, 0);
                    break;
                default:
                    station.ServerShow(task.Definition.DisplayName, task.Progress01, workers.Count);
                    break;
            }
        }

        internal void ServerIdle(TaskStation station, float dt)
        {
            if (!_bound.TryGetValue(station, out TaskInstance task))
                return;
            task.Idle(dt);
            if (task.StepElapsed <= 0f && task.CurrentStepIndex == 0 && task.IdleSeconds > graceSeconds)
            {
                // Fully decayed and abandoned: forget it.
                Unbind(station);
                _active.Remove(task);
                station.ServerShow(null, 0f, 0);
                return;
            }
            station.ServerShow(task.Definition.DisplayName, task.Progress01, 0);
        }

        internal void ServerStationStopped(TaskStation station)
        {
            if (_bound.TryGetValue(station, out TaskInstance task))
                _active.Remove(task);
            Unbind(station);
        }

        // ------------------------------------------------------------------ internals

        private TaskInstance ResolveInstance(TaskStation station)
        {
            if (_bound.TryGetValue(station, out TaskInstance bound))
                return bound;

            // Continue a multi-step task whose next step happens at this kind of station.
            foreach (TaskInstance t in _active)
            {
                if (!_bound.ContainsValue(t) && t.CurrentStep != null && t.CurrentStep.Station == station.Type)
                {
                    _bound[station] = t;
                    return t;
                }
            }

            TaskDefinition def = FindTaskFor(station.Type);
            if (def == null)
                return null;

            var task = new TaskInstance(def) { GraceSeconds = graceSeconds, DecayPerSecond = decayPerSecond };
            _active.Add(task);
            _bound[station] = task;
            Debug.Log($"[Tasks] Started '{def.DisplayName}' (#{task.Id}) at {station.name}");
            TaskStarted?.Invoke(task);
            return task;
        }

        private void Complete(TaskInstance task, TaskStation station)
        {
            Unbind(station);
            _active.Remove(task);
            station.ServerShow(null, 0f, 0);
            Debug.Log($"[Tasks] Completed '{task.Definition.DisplayName}' (#{task.Id}) by client(s) {string.Join(",", task.Contributors)} — {task.Definition.Points} pts");
            station.ServerNotifyCompleted(task);
            TaskCompleted?.Invoke(task, task.Contributors);
        }

        private void Unbind(TaskStation station) => _bound.Remove(station);

        private static void EmitNoise(TaskInstance task, TaskStation station, IReadOnlyCollection<int> workers, float dt)
        {
            NoiseProfile noise = task.Definition.Noise;
            if (noise.IsSilent)
                return;
            task.NoiseTimer += dt;
            if (task.NoiseTimer < noise.interval)
                return;
            task.NoiseTimer -= noise.interval;
            int source = -1;
            foreach (int id in workers)
            {
                source = id;
                break;
            }
            NoiseSystem.Emit(station.transform.position, noise.loudness, noise.type, source);
        }
    }
}
