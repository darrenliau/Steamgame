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

        /// <summary>Host, set by the game mode: may these players start this task now? (null = always)</summary>
        public Func<TaskDefinition, IReadOnlyCollection<int>, bool> StartFilter { get; set; }
        /// <summary>Host, set by the game mode: score a completed task; returns the points awarded. (null = definition points)</summary>
        public Func<TaskInstance, IReadOnlyList<int>, int> CompletionScorer { get; set; }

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

        /// <summary>
        /// Players worked at a station for <paramref name="dt"/>. Returns the step that just finished (so the
        /// station can use up its required item), or null.
        /// </summary>
        internal TaskStep ServerWork(TaskStation station, IReadOnlyCollection<int> workers, float dt)
        {
            TaskInstance task = ResolveInstance(station, workers);
            if (task == null)
                return null;

            TaskStep step = task.CurrentStep;
            WorkResult result = task.Work(workers, dt);
            if (result == WorkResult.Progressed && !step.Automatic)
                EmitNoise(task, station, workers, dt);
            return HandleResult(task, station, result, step, workers.Count);
        }

        internal void ServerIdle(TaskStation station, float dt)
        {
            if (!_bound.TryGetValue(station, out TaskInstance task))
                return;
            if (task.IsAutomaticStep)
            {
                TaskStep step = task.CurrentStep;
                HandleResult(task, station, task.TickAutomatic(dt), step, 0);
                return;
            }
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

        /// <summary>
        /// Host: the Boss caught someone here — the half-finished task is reset (progress lost). Automatic steps
        /// (the microwave already running) are left alone. Returns the cancelled task's definition, or null.
        /// </summary>
        public TaskDefinition ServerCancel(TaskStation station)
        {
            if (station == null || !_bound.TryGetValue(station, out TaskInstance task) || task.IsAutomaticStep)
                return null;
            Unbind(station);
            _active.Remove(task);
            station.ServerShow(null, 0f, 0);
            Debug.Log($"[Tasks] '{task.Definition.DisplayName}' (#{task.Id}) at {station.name} reset by the Boss");
            return task.Definition;
        }

        internal void ServerStationStopped(TaskStation station)
        {
            if (_bound.TryGetValue(station, out TaskInstance task))
                _active.Remove(task);
            Unbind(station);
        }

        // ------------------------------------------------------------------ internals

        private TaskInstance ResolveInstance(TaskStation station, IReadOnlyCollection<int> workers)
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
            if (def != null && StartFilter != null && !StartFilter(def, workers))
                return null; // e.g. not on this team's Slacker List
            if (def == null)
                return null;

            var task = new TaskInstance(def) { GraceSeconds = graceSeconds, DecayPerSecond = decayPerSecond };
            _active.Add(task);
            _bound[station] = task;
            Debug.Log($"[Tasks] Started '{def.DisplayName}' (#{task.Id}) at {station.name}");
            TaskStarted?.Invoke(task);
            return task;
        }

        private TaskStep HandleResult(TaskInstance task, TaskStation station, WorkResult result, TaskStep step, int workers)
        {
            switch (result)
            {
                case WorkResult.TaskCompleted:
                    Complete(task, station);
                    return step;
                case WorkResult.StepCompleted:
                    // Stay here if the next step happens at this kind of station (e.g. microwave → microwaving);
                    // otherwise free the station for the next step elsewhere.
                    if (task.CurrentStep.Station == station.Type)
                        station.ServerShow(task.Definition.DisplayName, task.Progress01, 0);
                    else
                    {
                        Unbind(station);
                        station.ServerShow(null, 0f, 0);
                    }
                    Debug.Log($"[Tasks] '{task.Definition.DisplayName}' (#{task.Id}) step {task.CurrentStepIndex} of {task.Definition.Steps.Count} done");
                    return step;
                default:
                    station.ServerShow(task.Definition.DisplayName, task.Progress01, workers);
                    return null;
            }
        }

        private void Complete(TaskInstance task, TaskStation station)
        {
            Unbind(station);
            _active.Remove(task);
            station.ServerShow(null, 0f, 0);
            // A machine finishing by itself goes *ding* (the microwave) — the Boss can hear it too.
            if (task.Definition.Steps[task.Definition.Steps.Count - 1].Automatic)
                NoiseSystem.Emit(station.transform.position, 0.35f, NoiseType.Ding, -1);
            Debug.Log($"[Tasks] Completed '{task.Definition.DisplayName}' (#{task.Id}) by client(s) {string.Join(",", task.Contributors)} — {task.Definition.Points} pts");
            task.AwardedPoints = CompletionScorer != null ? CompletionScorer(task, task.Contributors) : task.Definition.Points;
            station.ServerNotifyCompleted(task);
            SpawnCompletionEffect(task, station);
            TaskCompleted?.Invoke(task, task.Contributors);
        }

        private static void SpawnCompletionEffect(TaskInstance task, TaskStation station)
        {
            FishNet.Object.NetworkObject prefab = task.Definition.CompletionEffect;
            if (prefab == null || station.NetworkManager == null)
                return;
            FishNet.Object.NetworkObject effect = Instantiate(prefab, station.transform.position, Quaternion.identity);
            station.NetworkManager.ServerManager.Spawn(effect);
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
