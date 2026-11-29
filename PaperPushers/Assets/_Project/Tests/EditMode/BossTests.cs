using System.Collections.Generic;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Match;
using UnityEngine;

namespace PaperPushers.Tests
{
    /// <summary>Phase 4: the Boss's senses (pure maths), his state machine and the penalty rules.</summary>
    public class BossTests
    {
        // ------------------------------------------------------------------ vision / hearing (P4.2)

        [Test]
        public void VisionCone_SeesAheadNotBehindOrBeyondRange()
        {
            Vector3 eye = new Vector3(0f, 1.6f, 0f);
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(0f, 1f, 8f), 110f, 13f, 1.8f), Is.True, "straight ahead");
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(5f, 1f, 5f), 110f, 13f, 1.8f), Is.True, "45° is inside a 110° cone");
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(8f, 1f, 2f), 110f, 13f, 1.8f), Is.False, "76° is outside");
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(0f, 1f, -6f), 110f, 13f, 1.8f), Is.False, "behind him");
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(0f, 1f, 14f), 110f, 13f, 1.8f), Is.False, "beyond range");
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(0f, 0.3f, -1.2f), 110f, 13f, 1.8f), Is.True, "right behind him: sensed");
            Assert.That(BossRules.InVisionCone(eye, Vector3.forward, new Vector3(0f, 0.2f, 6f), 110f, 13f, 1.8f), Is.True, "lying on the floor ahead still counts");
        }

        [Test]
        public void Visibility_CloserIsClearer()
        {
            Assert.That(BossRules.Visibility(1f, 13f), Is.GreaterThan(BossRules.Visibility(10f, 13f)));
            Assert.That(BossRules.Visibility(13f, 13f), Is.EqualTo(0.25f), "edge of range still counts a bit");
            Assert.That(BossRules.Visibility(0f, 13f), Is.EqualTo(1f));
        }

        [Test]
        public void Hearing_FallsOffWithDistanceAndWalls()
        {
            float near = BossRules.Heard(0.4f, 2f, 0, 22f, 0.45f);
            float far = BossRules.Heard(0.4f, 15f, 0, 22f, 0.45f);
            float walled = BossRules.Heard(0.4f, 2f, 1, 22f, 0.45f);
            Assert.That(near, Is.GreaterThan(far));
            Assert.That(walled, Is.EqualTo(near * 0.45f).Within(1e-5f), "one wall muffles by the attenuation");
            Assert.That(BossRules.Heard(0.4f, 2f, 2, 22f, 0.45f), Is.EqualTo(near * 0.45f * 0.45f).Within(1e-5f));
            Assert.That(BossRules.Heard(1f, 22f, 0, 22f, 0.45f), Is.EqualTo(0f), "silent at the edge of hearing");
            Assert.That(BossRules.Heard(0f, 1f, 0, 22f, 0.45f), Is.EqualTo(0f));
        }

        [Test]
        public void Snoring_HeardAcrossTheOpenPlanButNotThroughTwoWallsFarAway()
        {
            var p = ScriptableObject.CreateInstance<BossProfile>();
            // Power Nap snore = 0.4 loudness.
            Assert.That(BossRules.Heard(0.4f, 6f, 1, p.hearingRange, p.wallAttenuation), Is.GreaterThanOrEqualTo(p.investigateThreshold), "next room: he comes to look");
            Assert.That(BossRules.Heard(0.4f, 18f, 2, p.hearingRange, p.wallAttenuation), Is.LessThan(p.investigateThreshold), "far side of the office: he doesn't");
        }

        [Test]
        public void Suspicious_OnlyWhenSlackingAndNotLookingBusy()
        {
            Assert.That(BossRules.IsSuspicious(true, false, false, false), Is.True);
            Assert.That(BossRules.IsSuspicious(false, true, false, false), Is.True);
            Assert.That(BossRules.IsSuspicious(false, false, true, false), Is.True);
            Assert.That(BossRules.IsSuspicious(false, false, false, false), Is.False);
            Assert.That(BossRules.IsSuspicious(true, true, true, true), Is.False, "Look Busy beats everything");
        }

        [Test]
        public void Escalation_RisesThroughTheDay()
        {
            Assert.That(BossRules.Escalation(9 * 60), Is.EqualTo(0f));
            Assert.That(BossRules.Escalation(13 * 60), Is.EqualTo(0.5f));
            Assert.That(BossRules.Escalation(17 * 60), Is.EqualTo(1f));
            Assert.That(BossRules.Escalation(18 * 60), Is.EqualTo(1f));
        }

        [Test]
        public void SuspicionMeter_FillsWhenSeeingAndDrains()
        {
            float s = 0f;
            for (int i = 0; i < 10; i++)
                s = BossRules.StepSuspicion(s, 1f, 0.9f, 0.12f, 0.1f);
            Assert.That(s, Is.EqualTo(0.9f).Within(1e-4f));
            s = BossRules.StepSuspicion(s, 1f, 0.9f, 0.12f, 1f);
            Assert.That(s, Is.EqualTo(1f), "clamped");
            s = BossRules.StepSuspicion(s, 0f, 0.9f, 0.12f, 2f);
            Assert.That(s, Is.EqualTo(0.76f).Within(1e-4f));
            Assert.That(BossRules.StepSuspicion(0.05f, 0f, 0.9f, 0.12f, 1f), Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------ state machine (P4.3)

        private static readonly Vector3 Home = new Vector3(-15f, 0f, 10f);
        private static readonly Vector3[] Route = { new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f), new Vector3(10f, 0f, 10f) };

        private static BossBrain Brain(out BossProfile p)
        {
            p = ScriptableObject.CreateInstance<BossProfile>();
            var b = new BossBrain(p, Route, Home);
            b.SetActive(true);
            return b;
        }

        private static void Run(BossBrain b, float seconds, Vector3 position, bool arrived = false,
            IReadOnlyList<BossSighting> seen = null, System.Func<int, BossTargetStatus> target = null)
        {
            for (float t = 0f; t < seconds; t += 0.1f)
                b.Tick(0.1f, position, arrived, seen, target);
        }

        [Test]
        public void Idle_AtHisDeskUntilTheShiftStarts()
        {
            var b = new BossBrain(ScriptableObject.CreateInstance<BossProfile>(), Route, Home);
            Assert.That(b.State, Is.EqualTo(BossState.Idle));
            Assert.That(b.Destination, Is.EqualTo(Home));
            b.Hear(Vector3.zero, 1f);
            Assert.That(b.State, Is.EqualTo(BossState.Idle), "ignores noise off-shift");
            b.SetActive(true);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol));
            b.SetActive(false);
            Assert.That(b.State, Is.EqualTo(BossState.Idle));
            Assert.That(b.Destination, Is.EqualTo(Home));
        }

        [Test]
        public void Patrol_VisitsWaypointsInOrderWithAPause()
        {
            BossBrain b = Brain(out BossProfile p);
            Assert.That(b.Destination, Is.EqualTo(Route[0]));
            Run(b, p.waypointDwell - 0.3f, Route[0], arrived: true);
            Assert.That(b.Destination, Is.EqualTo(Route[0]), "still looking around");
            Assert.That(b.LookingAround, Is.True);
            Run(b, 0.6f, Route[0], arrived: true);
            Assert.That(b.Destination, Is.EqualTo(Route[1]));
            Run(b, p.waypointDwell + 0.3f, Route[1], arrived: true);
            Run(b, p.waypointDwell + 0.3f, Route[2], arrived: true);
            Assert.That(b.Destination, Is.EqualTo(Route[0]), "loops");
        }

        [Test]
        public void Patrol_PausesGetShorterTowards5pm()
        {
            BossBrain b = Brain(out BossProfile p);
            b.Escalation = 1f;
            Run(b, p.waypointDwellAt5pm + 0.2f, Route[0], arrived: true);
            Assert.That(b.Destination, Is.EqualTo(Route[1]));
        }

        [Test]
        public void Noise_SendsHimToLookThenBackToPatrol()
        {
            BossBrain b = Brain(out BossProfile p);
            var noise = new Vector3(5f, 0f, 5f);
            b.Hear(noise, p.investigateThreshold * 0.5f);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol), "too quiet");
            b.Hear(noise, 0.3f);
            Assert.That(b.State, Is.EqualTo(BossState.Investigate));
            Assert.That(b.Destination, Is.EqualTo(noise));
            Assert.That(b.Suspicion, Is.GreaterThan(0f).And.LessThanOrEqualTo(p.noiseSuspicionCap));
            Run(b, p.investigateLookSeconds + 0.2f, noise, arrived: true);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol));
        }

        [Test]
        public void Noise_AloneNeverFillsTheMeter()
        {
            BossBrain b = Brain(out BossProfile p);
            for (int i = 0; i < 20; i++)
                b.Hear(new Vector3(5f, 0f, 5f), 1f);
            Assert.That(b.Suspicion, Is.LessThanOrEqualTo(p.noiseSuspicionCap));
            Assert.That(b.State, Is.EqualTo(BossState.Investigate));
        }

        [Test]
        public void Investigate_GivesUpAfterTimeout()
        {
            BossBrain b = Brain(out BossProfile p);
            b.Hear(new Vector3(50f, 0f, 50f), 0.5f);
            Run(b, p.investigateTimeout + 0.2f, Vector3.zero);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol));
        }

        [Test]
        public void Seeing_SlackingFillsMeterThenConfrontsAndCatches()
        {
            BossBrain b = Brain(out BossProfile p);
            int caught = -1;
            b.Caught += id => caught = id;
            var slacker = new Vector3(4f, 0f, 0f);
            var seen = new[] { new BossSighting(7, slacker, 1f) };
            var status = new BossTargetStatus(true, slacker, suspicious: true, busy: false);

            Run(b, 0.5f, Vector3.zero, seen: seen);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol), "meter still filling");
            Assert.That(b.Suspicion, Is.GreaterThan(0.3f));
            Run(b, 1f, Vector3.zero, seen: seen, target: _ => status);
            Assert.That(b.State, Is.EqualTo(BossState.Confront));
            Assert.That(b.Target, Is.EqualTo(7));
            Assert.That(b.Destination, Is.EqualTo(slacker));
            Assert.That(b.Hurrying, Is.True);

            b.Tick(0.1f, slacker + new Vector3(1f, 0f, 0f), false, seen, _ => status);
            Assert.That(caught, Is.EqualTo(7));
            Assert.That(b.State, Is.EqualTo(BossState.Lecture));
            Run(b, p.lectureSeconds + 0.2f, slacker);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol));
            Assert.That(b.Suspicion, Is.EqualTo(0f));
            Assert.That(b.Target, Is.EqualTo(-1));
        }

        [Test]
        public void Confront_LookBusyMakesHimLeave()
        {
            BossBrain b = Brain(out _);
            int caught = -1;
            b.Caught += id => caught = id;
            var slacker = new Vector3(4f, 0f, 0f);
            Run(b, 1.5f, Vector3.zero, seen: new[] { new BossSighting(3, slacker, 1f) },
                target: _ => new BossTargetStatus(true, slacker, true, false));
            Assert.That(b.State, Is.EqualTo(BossState.Confront));
            Run(b, 0.3f, slacker, target: _ => new BossTargetStatus(true, slacker, false, busy: true));
            Assert.That(b.State, Is.EqualTo(BossState.Patrol));
            Assert.That(caught, Is.EqualTo(-1), "busy players are ignored");
        }

        [Test]
        public void Confront_StoppingTooLateStillGetsYouCaught_StoppingEarlyDoesNot()
        {
            BossBrain b = Brain(out BossProfile p);
            int caught = -1;
            b.Caught += id => caught = id;
            var slacker = new Vector3(8f, 0f, 0f);
            Run(b, 1.5f, Vector3.zero, seen: new[] { new BossSighting(5, slacker, 1f) },
                target: _ => new BossTargetStatus(true, slacker, true, false));
            Assert.That(b.State, Is.EqualTo(BossState.Confront));

            // They stop slacking; he arrives within the grace period → still caught.
            Run(b, p.evidenceGrace * 0.5f, new Vector3(4f, 0f, 0f), target: _ => new BossTargetStatus(true, slacker, false, false));
            b.Tick(0.1f, slacker, false, null, _ => new BossTargetStatus(true, slacker, false, false));
            Assert.That(caught, Is.EqualTo(5));

            // Second time: they stop long before he gets there → he only investigates.
            BossBrain b2 = Brain(out _);
            int caught2 = -1;
            b2.Caught += id => caught2 = id;
            Run(b2, 1.5f, Vector3.zero, seen: new[] { new BossSighting(5, slacker, 1f) },
                target: _ => new BossTargetStatus(true, slacker, true, false));
            Run(b2, p.evidenceGrace + 0.3f, new Vector3(1f, 0f, 0f), target: _ => new BossTargetStatus(true, slacker, false, false));
            Assert.That(caught2, Is.EqualTo(-1));
            Assert.That(b2.State, Is.EqualTo(BossState.Investigate));
            Assert.That(b2.Destination, Is.EqualTo(slacker), "checks where he last saw them");
        }

        [Test]
        public void Confront_RunawayEscapesAfterTimeout()
        {
            BossBrain b = Brain(out BossProfile p);
            int caught = -1;
            b.Caught += id => caught = id;
            var far = new Vector3(30f, 0f, 0f);
            Run(b, 1.5f, Vector3.zero, seen: new[] { new BossSighting(2, far, 1f) },
                target: _ => new BossTargetStatus(true, far, true, false));
            Run(b, p.confrontTimeout + 0.2f, Vector3.zero, target: _ => new BossTargetStatus(true, far, true, false));
            Assert.That(caught, Is.EqualTo(-1));
            Assert.That(b.State, Is.EqualTo(BossState.Investigate));
        }

        [Test]
        public void Passive_NoticesButNeverConfronts()
        {
            BossBrain b = Brain(out _);
            b.Passive = true;
            int caught = -1;
            b.Caught += id => caught = id;
            var slacker = new Vector3(4f, 0f, 0f);
            Run(b, 3f, Vector3.zero, seen: new[] { new BossSighting(1, slacker, 1f) }, target: _ => new BossTargetStatus(true, slacker, true, false));
            Assert.That(b.State, Is.EqualTo(BossState.Investigate));
            Assert.That(b.Suspicion, Is.EqualTo(1f));
            Run(b, 3f, slacker, seen: new[] { new BossSighting(1, slacker, 1f) }, target: _ => new BossTargetStatus(true, slacker, true, false));
            Assert.That(caught, Is.EqualTo(-1));
        }

        [Test]
        public void Tip_SendsHimHurryingAndDistractionPullsHimAway()
        {
            BossBrain b = Brain(out BossProfile p);
            var tip = new Vector3(-8f, 0f, -11f);
            b.Tip(tip);
            Assert.That(b.State, Is.EqualTo(BossState.Investigate));
            Assert.That(b.Hurrying, Is.True);
            Assert.That(b.Destination, Is.EqualTo(tip));

            var alarm = new Vector3(0f, 0f, -14f);
            b.Distract(alarm, 5f);
            Assert.That(b.State, Is.EqualTo(BossState.Distracted));
            Assert.That(b.Destination, Is.EqualTo(alarm));
            b.Hear(Vector3.zero, 1f);
            b.Tip(tip);
            Run(b, 1f, alarm, arrived: true, seen: new[] { new BossSighting(1, alarm, 1f) });
            Assert.That(b.State, Is.EqualTo(BossState.Distracted), "ignores noise, tips and slacking while distracted");
            Assert.That(b.Suspicion, Is.EqualTo(0f));
            Run(b, 4.5f, alarm, arrived: true);
            Assert.That(b.State, Is.EqualTo(BossState.Patrol));
        }

        [Test]
        public void Distraction_InterruptsAChase()
        {
            BossBrain b = Brain(out _);
            var slacker = new Vector3(4f, 0f, 0f);
            Run(b, 1.5f, Vector3.zero, seen: new[] { new BossSighting(9, slacker, 1f) }, target: _ => new BossTargetStatus(true, slacker, true, false));
            Assert.That(b.State, Is.EqualTo(BossState.Confront));
            b.Distract(new Vector3(0f, 0f, -14f), 5f);
            Assert.That(b.State, Is.EqualTo(BossState.Distracted));
            Assert.That(b.Target, Is.EqualTo(-1));
        }

        // ------------------------------------------------------------------ penalties (P4.3)

        [Test]
        public void Penalty_TaskValueOrDefault_ScoreNeverNegative()
        {
            Assert.That(PenaltyRules.PointsLost(15, 5), Is.EqualTo(15));
            Assert.That(PenaltyRules.PointsLost(0, 5), Is.EqualTo(5));
            Assert.That(PenaltyRules.Deduct(20, 15), Is.EqualTo(5));
            Assert.That(PenaltyRules.Deduct(10, 15), Is.EqualTo(0));
        }

        [Test]
        public void Penalty_ThirdWarningMeansHr()
        {
            Assert.That(PenaltyRules.SendsToHr(1, 3), Is.False);
            Assert.That(PenaltyRules.SendsToHr(2, 3), Is.False);
            Assert.That(PenaltyRules.SendsToHr(3, 3), Is.True);
            Assert.That(PenaltyRules.Ready(30f, 29f), Is.False);
            Assert.That(PenaltyRules.Ready(30f, 30f), Is.True);
        }
    }
}
