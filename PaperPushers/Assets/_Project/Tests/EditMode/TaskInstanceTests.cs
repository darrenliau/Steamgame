using NUnit.Framework;
using PaperPushers.Player;
using PaperPushers.Tasks;

namespace PaperPushers.Tests
{
    public class TaskInstanceTests
    {
        private static readonly int[] Alice = { 1 };
        private static readonly int[] Bob = { 2 };
        private static readonly int[] Both = { 1, 2 };

        private static TaskInstance Task(params TaskStep[] steps) =>
            new TaskInstance(TaskDefinition.Create("t", "Test", 10, true, default, PoseType.Normal, steps));

        /// <summary>Work in 0.125 s ticks (exact in binary floating point); returns the result of the last tick.</summary>
        private static WorkResult WorkFor(TaskInstance t, int[] workers, float seconds)
        {
            WorkResult last = WorkResult.None;
            for (float s = 0f; s < seconds - 0.0001f; s += 0.125f)
                last = t.Work(workers, 0.125f);
            return last;
        }

        private static void IdleFor(TaskInstance t, float seconds)
        {
            for (float s = 0f; s < seconds - 0.0001f; s += 0.125f)
                t.Idle(0.125f);
        }

        [Test]
        public void SingleStepCompletesAfterHoldDuration()
        {
            TaskInstance t = Task(new TaskStep(StationType.Closet, 2f));
            Assert.That(WorkFor(t, Alice, 1f), Is.EqualTo(WorkResult.Progressed));
            Assert.That(t.Progress01, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(WorkFor(t, Alice, 1f), Is.EqualTo(WorkResult.TaskCompleted));
            Assert.That(t.IsCompleted, Is.True);
            Assert.That(t.Contributors, Is.EqualTo(Alice));
        }

        [Test]
        public void CompletionIsReportedExactlyOnce()
        {
            TaskInstance t = Task(new TaskStep(StationType.Closet, 1f));
            int completions = 0;
            for (int i = 0; i < 40; i++)
            {
                if (t.Work(Alice, 0.1f) == WorkResult.TaskCompleted)
                    completions++;
            }
            Assert.That(completions, Is.EqualTo(1));
        }

        [Test]
        public void MultiStepAdvancesThroughStations()
        {
            TaskInstance t = Task(new TaskStep(StationType.Fridge, 1f), new TaskStep(StationType.Microwave, 2f));
            Assert.That(WorkFor(t, Alice, 1f), Is.EqualTo(WorkResult.StepCompleted));
            Assert.That(t.CurrentStep.Station, Is.EqualTo(StationType.Microwave));
            Assert.That(t.Progress01, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(WorkFor(t, Alice, 2f), Is.EqualTo(WorkResult.TaskCompleted));
        }

        [Test]
        public void MultiPlayerStepNeedsEnoughPlayersAtOnce()
        {
            TaskInstance t = Task(new TaskStep(StationType.Reception, 1f, playersRequired: 2));
            Assert.That(WorkFor(t, Alice, 2f), Is.EqualTo(WorkResult.NeedMorePlayers));
            Assert.That(t.StepElapsed, Is.EqualTo(0f));
            Assert.That(WorkFor(t, Both, 1f), Is.EqualTo(WorkResult.TaskCompleted));
            Assert.That(t.Contributors, Is.EquivalentTo(Both));
        }

        [Test]
        public void ContributorsAccumulateAcrossPlayers()
        {
            TaskInstance t = Task(new TaskStep(StationType.Desk, 2f));
            WorkFor(t, Alice, 1f);
            WorkFor(t, Bob, 1f);
            Assert.That(t.IsCompleted, Is.True);
            Assert.That(t.Contributors, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void InterruptionKeepsProgressDuringGrace()
        {
            TaskInstance t = Task(new TaskStep(StationType.Closet, 8f));
            WorkFor(t, Alice, 4f);
            IdleFor(t, 2.75f); // grace is 3 s
            Assert.That(t.StepElapsed, Is.EqualTo(4f).Within(0.01f));
        }

        [Test]
        public void InterruptionDecaysAfterGrace()
        {
            TaskInstance t = Task(new TaskStep(StationType.Closet, 8f));
            WorkFor(t, Alice, 4f);
            IdleFor(t, 5f); // 3 s grace + 2 s of decay at 1 s/s
            Assert.That(t.StepElapsed, Is.EqualTo(2f).Within(0.15f));
            IdleFor(t, 10f);
            Assert.That(t.StepElapsed, Is.EqualTo(0f));
        }

        [Test]
        public void ResumingResetsTheGraceTimer()
        {
            TaskInstance t = Task(new TaskStep(StationType.Closet, 8f));
            WorkFor(t, Alice, 2f);
            IdleFor(t, 2.5f);
            WorkFor(t, Alice, 1f);
            IdleFor(t, 2.5f);
            Assert.That(t.StepElapsed, Is.EqualTo(3f).Within(0.01f));
        }

        // ---- P2.3 automatic steps (e.g. microwaving)

        private static TaskInstance MicrowaveFish() =>
            Task(new TaskStep(StationType.Microwave, 2f), new TaskStep(StationType.Microwave, 4f, automatic: true));

        [Test]
        public void AutomaticStepRunsWithoutPlayers()
        {
            TaskInstance t = MicrowaveFish();
            Assert.That(WorkFor(t, Alice, 2f), Is.EqualTo(WorkResult.StepCompleted));
            Assert.That(t.IsAutomaticStep, Is.True);
            WorkResult last = WorkResult.None;
            for (float s = 0f; s < 4f - 0.0001f; s += 0.125f)
                last = t.TickAutomatic(0.125f);
            Assert.That(last, Is.EqualTo(WorkResult.TaskCompleted));
            Assert.That(t.Contributors, Is.EqualTo(Alice), "only the hands-on step's players get credit");
        }

        [Test]
        public void AutomaticStepDoesNotDecay()
        {
            TaskInstance t = MicrowaveFish();
            WorkFor(t, Alice, 2f);
            t.TickAutomatic(1f);
            IdleFor(t, 10f);
            Assert.That(t.StepElapsed, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void HoldingDuringAutomaticStepDoesNotSpeedItUpOrAddCredit()
        {
            TaskInstance t = MicrowaveFish();
            WorkFor(t, Alice, 2f);
            WorkFor(t, Bob, 1f);
            Assert.That(t.StepElapsed, Is.EqualTo(1f).Within(0.001f));
            Assert.That(t.Contributors, Is.EqualTo(Alice));
        }

        [Test]
        public void TickAutomaticIgnoresHandsOnSteps()
        {
            TaskInstance t = MicrowaveFish();
            Assert.That(t.TickAutomatic(5f), Is.EqualTo(WorkResult.None));
            Assert.That(t.StepElapsed, Is.EqualTo(0f));
        }
    }
}
