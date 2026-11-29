using NUnit.Framework;
using PaperPushers.Interaction;
using UnityEngine;
using Hit = PaperPushers.Interaction.InteractionRules.Hit;

namespace PaperPushers.Tests
{
    public class InteractionRulesTests
    {
        [Test]
        public void WithinReach_InsideAndOnTheEdge()
        {
            Assert.That(InteractionRules.WithinReach(Vector3.zero, new Vector3(0f, 0f, 2f), 2.5f), Is.True);
            Assert.That(InteractionRules.WithinReach(Vector3.zero, new Vector3(0f, 0f, 2.5f), 2.5f), Is.True);
        }

        [Test]
        public void WithinReach_TooFar()
        {
            Assert.That(InteractionRules.WithinReach(Vector3.zero, new Vector3(2f, 0f, 2f), 2.5f), Is.False); // 2.83 m
        }

        [Test]
        public void HostAllowsSlackForMovementLag()
        {
            Vector3 target = new Vector3(0f, 0f, 3f);
            Assert.That(InteractionRules.WithinReach(Vector3.zero, target, InteractionRules.Reach), Is.False);
            Assert.That(InteractionRules.WithinReach(Vector3.zero, target, InteractionRules.Reach + InteractionRules.HostSlack), Is.True);
        }

        [Test]
        public void LineOfSight_NoHitsIsClear() =>
            Assert.That(InteractionRules.LineOfSightClear(new Hit[0], 2f), Is.True);

        [Test]
        public void LineOfSight_WallInBetweenBlocks() =>
            Assert.That(InteractionRules.LineOfSightClear(new[] { new Hit(1.2f, false), new Hit(2f, true) }, 2f), Is.False);

        [Test]
        public void LineOfSight_TargetAndSelfDoNotBlock() =>
            Assert.That(InteractionRules.LineOfSightClear(new[] { new Hit(0.1f, true), new Hit(2f, true) }, 2f), Is.True);

        [Test]
        public void LineOfSight_TriggersDoNotBlock() =>
            Assert.That(InteractionRules.LineOfSightClear(new[] { new Hit(1f, false, isTrigger: true) }, 2f), Is.True);

        [Test]
        public void LineOfSight_ObstacleBehindTargetDoesNotBlock() =>
            Assert.That(InteractionRules.LineOfSightClear(new[] { new Hit(2.5f, false) }, 2f), Is.True);
    }
}
