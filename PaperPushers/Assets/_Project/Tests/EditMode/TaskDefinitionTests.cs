using System.Collections.Generic;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEditor;
using UnityEngine;

namespace PaperPushers.Tests
{
    public class TaskDefinitionTests
    {
        private static TaskDefinition Make(params TaskStep[] steps) =>
            TaskDefinition.Create("t", "Test", 10, true, default, PoseType.Normal, steps);

        [Test]
        public void ValidDefinitionPasses()
        {
            var errors = new List<string>();
            Assert.That(Make(new TaskStep(StationType.Closet, 8f)).Validate(errors), Is.True, string.Join("; ", errors));
        }

        [Test]
        public void NoStepsFails()
        {
            var errors = new List<string>();
            Assert.That(Make().Validate(errors), Is.False);
            Assert.That(errors, Has.Some.Contains("at least one step"));
        }

        [Test]
        public void ZeroDurationFails()
        {
            var errors = new List<string>();
            Assert.That(Make(new TaskStep(StationType.Desk, 0f)).Validate(errors), Is.False);
            Assert.That(errors, Has.Some.Contains("hold duration"));
        }

        [Test]
        public void MissingStationFails()
        {
            var errors = new List<string>();
            Assert.That(Make(new TaskStep(StationType.None, 3f)).Validate(errors), Is.False);
            Assert.That(errors, Has.Some.Contains("no station"));
        }

        [Test]
        public void ZeroPlayersFails()
        {
            var errors = new List<string>();
            Assert.That(Make(new TaskStep(StationType.Desk, 3f, playersRequired: 0)).Validate(errors), Is.False);
        }

        [Test]
        public void EveryTaskAssetInDataIsValid()
        {
            string[] guids = AssetDatabase.FindAssets("t:TaskDefinition", new[] { "Assets/_Project/Data" });
            Assert.That(guids, Is.Not.Empty, "expected at least one task asset (PowerNap) — run Build Dev Scene");
            var errors = new List<string>();
            foreach (string guid in guids)
            {
                var def = AssetDatabase.LoadAssetAtPath<TaskDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                def.Validate(errors);
            }
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void PowerNapMatchesTheDesign()
        {
            var nap = AssetDatabase.LoadAssetAtPath<TaskDefinition>("Assets/_Project/Data/Tasks/PowerNap.asset");
            Assert.That(nap, Is.Not.Null);
            Assert.That(nap.IsForbidden, Is.True);
            Assert.That(nap.Steps.Count, Is.EqualTo(1));
            Assert.That(nap.Steps[0].Station, Is.EqualTo(StationType.Closet));
            Assert.That(nap.Steps[0].HoldDuration, Is.EqualTo(8f));
            Assert.That(nap.Noise.type, Is.EqualTo(NoiseType.Snore));
            Assert.That(nap.WorkPose, Is.EqualTo(PoseType.Sleeping));
        }

        [Test]
        public void AutomaticFirstStepFails()
        {
            var errors = new List<string>();
            Assert.That(Make(new TaskStep(StationType.Microwave, 5f, automatic: true)).Validate(errors), Is.False);
            Assert.That(errors, Has.Some.Contains("first step can't be automatic"));
        }

        [Test]
        public void MicrowaveFishMatchesTheDesign()
        {
            var task = AssetDatabase.LoadAssetAtPath<TaskDefinition>("Assets/_Project/Data/Tasks/MicrowaveFish.asset");
            Assert.That(task, Is.Not.Null);
            Assert.That(task.Steps.Count, Is.EqualTo(2));
            Assert.That(task.Steps[0].Station, Is.EqualTo(StationType.Microwave));
            Assert.That(task.Steps[0].RequiredItem, Is.Not.Null);
            Assert.That(task.Steps[0].RequiredItem.DisplayName, Is.EqualTo("Fish"));
            Assert.That(task.Steps[0].ConsumeItem, Is.True, "the fish goes into the microwave");
            Assert.That(task.Steps[1].Automatic, Is.True);
            Assert.That(task.Steps[1].HoldDuration, Is.EqualTo(10f), "microwaves for 10 s");
            Assert.That(task.CompletionEffect, Is.Not.Null, "leaves a stink zone");
        }
    }
}
