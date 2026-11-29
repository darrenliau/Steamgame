using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.Tasks
{
    public enum TaskState { Active, Completed }

    public enum WorkResult
    {
        /// <summary>Task already finished — nothing happened.</summary>
        None,
        Progressed,
        /// <summary>Not enough players working on this step at once; counted as idle.</summary>
        NeedMorePlayers,
        /// <summary>A step finished and the next one (possibly at another station) is now current.</summary>
        StepCompleted,
        /// <summary>The last step finished. Returned exactly once.</summary>
        TaskCompleted,
    }

    /// <summary>
    /// A live task in this match (host-owned). Pure C#: no Unity callbacks, so the progression rules are
    /// unit-tested directly (single/multi-step, multi-player, interruption).
    /// </summary>
    public sealed class TaskInstance
    {
        private static int _nextId = 1;

        private readonly List<int> _contributors = new List<int>();

        public int Id { get; }
        public TaskDefinition Definition { get; }
        public TaskState State { get; private set; } = TaskState.Active;
        public int CurrentStepIndex { get; private set; }
        /// <summary>Seconds of work done on the current step.</summary>
        public float StepElapsed { get; private set; }
        /// <summary>Seconds since anyone last made progress.</summary>
        public float IdleSeconds { get; private set; }
        /// <summary>Client ids of everyone who made progress, in order of first contribution.</summary>
        public IReadOnlyList<int> Contributors => _contributors;

        /// <summary>Seconds of work progress kept after an interruption before it starts to decay.</summary>
        public float GraceSeconds { get; set; } = 3f;
        /// <summary>Seconds of progress lost per idle second once the grace period is over.</summary>
        public float DecayPerSecond { get; set; } = 1f;

        /// <summary>Accumulates work time for periodic noise (used by TaskSystem).</summary>
        public float NoiseTimer { get; set; }

        /// <summary>Points the game mode awarded on completion (shown in the toast).</summary>
        public int AwardedPoints { get; set; }

        public TaskInstance(TaskDefinition definition)
        {
            Id = _nextId++;
            Definition = definition;
        }

        public bool IsCompleted => State == TaskState.Completed;
        public TaskStep CurrentStep => IsCompleted ? null : Definition.Steps[CurrentStepIndex];
        public float StepProgress01 => IsCompleted ? 1f : Mathf.Clamp01(StepElapsed / CurrentStep.HoldDuration);
        public float Progress01 => IsCompleted ? 1f : (CurrentStepIndex + StepProgress01) / Definition.Steps.Count;

        /// <summary>Players work on the current step for <paramref name="dt"/> seconds.</summary>
        public WorkResult Work(IReadOnlyCollection<int> workers, float dt)
        {
            if (IsCompleted)
                return WorkResult.None;
            if (IsAutomaticStep) // holding E doesn't speed up the microwave
                return TickAutomatic(dt);

            if (workers == null || workers.Count < CurrentStep.PlayersRequired)
            {
                Idle(dt);
                return WorkResult.NeedMorePlayers;
            }

            IdleSeconds = 0f;
            foreach (int id in workers)
            {
                if (!_contributors.Contains(id))
                    _contributors.Add(id);
            }

            StepElapsed += dt;
            if (StepElapsed < CurrentStep.HoldDuration)
                return WorkResult.Progressed;

            StepElapsed = 0f;
            CurrentStepIndex++;
            if (CurrentStepIndex >= Definition.Steps.Count)
            {
                CurrentStepIndex = Definition.Steps.Count - 1;
                State = TaskState.Completed;
                return WorkResult.TaskCompleted;
            }
            return WorkResult.StepCompleted;
        }

        /// <summary>True when the current step runs by itself (e.g. microwaving).</summary>
        public bool IsAutomaticStep => !IsCompleted && CurrentStep.Automatic;

        /// <summary>Advance an automatic step (no players needed). Other steps are unaffected.</summary>
        public WorkResult TickAutomatic(float dt)
        {
            if (!IsAutomaticStep)
                return WorkResult.None;
            IdleSeconds = 0f;
            StepElapsed += dt;
            if (StepElapsed < CurrentStep.HoldDuration)
                return WorkResult.Progressed;
            StepElapsed = 0f;
            CurrentStepIndex++;
            if (CurrentStepIndex >= Definition.Steps.Count)
            {
                CurrentStepIndex = Definition.Steps.Count - 1;
                State = TaskState.Completed;
                return WorkResult.TaskCompleted;
            }
            return WorkResult.StepCompleted;
        }

        /// <summary>Nobody is working: keep progress for the grace period, then let it decay.</summary>
        public void Idle(float dt)
        {
            if (IsCompleted || IsAutomaticStep)
                return;
            IdleSeconds += dt;
            if (IdleSeconds > GraceSeconds)
                StepElapsed = Mathf.Max(0f, StepElapsed - DecayPerSecond * dt);
        }
    }
}
