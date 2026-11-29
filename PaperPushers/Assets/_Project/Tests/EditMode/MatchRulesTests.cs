using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Match;

namespace PaperPushers.Tests
{
    public class MatchRulesTests
    {
        // ---- P3.1 flow + clock

        [Test]
        public void FlowFollowsLobbyBriefingShiftResults()
        {
            Assert.That(MatchFlow.CanMove(MatchPhase.Lobby, MatchPhase.Briefing), Is.True);
            Assert.That(MatchFlow.CanMove(MatchPhase.Briefing, MatchPhase.Shift), Is.True);
            Assert.That(MatchFlow.CanMove(MatchPhase.Shift, MatchPhase.Results), Is.True);
            Assert.That(MatchFlow.CanMove(MatchPhase.Results, MatchPhase.Lobby), Is.True);
            Assert.That(MatchFlow.CanMove(MatchPhase.Lobby, MatchPhase.Shift), Is.False, "no skipping the briefing");
            Assert.That(MatchFlow.CanMove(MatchPhase.Results, MatchPhase.Shift), Is.False);
            Assert.That(MatchFlow.CanMove(MatchPhase.Shift, MatchPhase.Lobby), Is.True, "host can abort");
            Assert.That(MatchFlow.CanMove(MatchPhase.Lobby, MatchPhase.Lobby), Is.False);
        }

        [Test]
        public void ClockRunsNineToFive()
        {
            Assert.That(ShiftClockMath.Format(ShiftClockMath.MinutesOfDay(0f, 600f)), Is.EqualTo("09:00"));
            Assert.That(ShiftClockMath.Format(ShiftClockMath.MinutesOfDay(300f, 600f)), Is.EqualTo("13:00"));
            Assert.That(ShiftClockMath.Format(ShiftClockMath.MinutesOfDay(600f, 600f)), Is.EqualTo("17:00"));
            Assert.That(ShiftClockMath.Format(ShiftClockMath.MinutesOfDay(9999f, 600f)), Is.EqualTo("17:00"), "clamped");
            Assert.That(ShiftClockMath.IsOver(ShiftClockMath.MinutesOfDay(600f, 600f)), Is.True);
            Assert.That(ShiftClockMath.IsOver(ShiftClockMath.MinutesOfDay(599f, 600f)), Is.False);
            Assert.That(ShiftClockMath.Hour(ShiftClockMath.MinutesOfDay(150f, 600f)), Is.EqualTo(11));
            Assert.That(ShiftClockMath.RealSecondsPerHour(600f), Is.EqualTo(75f));
        }

        // ---- P3.2 teams

        [TestCase(1, 1, 0)]
        [TestCase(2, 1, 1)]
        [TestCase(3, 2, 1)]
        [TestCase(5, 3, 2)]
        [TestCase(10, 5, 5)]
        public void BalanceSplitsEvenly(int players, int expectedAccounts, int expectedMarketing)
        {
            Dictionary<int, TeamId> teams = TeamRules.Balance(Enumerable.Range(0, players));
            Assert.That(teams.Count(t => t.Value == TeamId.Accounts), Is.EqualTo(expectedAccounts));
            Assert.That(teams.Count(t => t.Value == TeamId.Marketing), Is.EqualTo(expectedMarketing));
        }

        [Test]
        public void LateJoinersGoToTheSmallerTeam()
        {
            Assert.That(TeamRules.TeamForNewPlayer(2, 1), Is.EqualTo(TeamId.Marketing));
            Assert.That(TeamRules.TeamForNewPlayer(1, 2), Is.EqualTo(TeamId.Accounts));
            Assert.That(TeamRules.TeamForNewPlayer(2, 2), Is.EqualTo(TeamId.Accounts));
        }

        [Test]
        public void SwitchOnlyIfStillBalanced()
        {
            Assert.That(TeamRules.CanSwitch(TeamId.Accounts, 2, 1), Is.True, "2v1 → 1v2");
            Assert.That(TeamRules.CanSwitch(TeamId.Marketing, 1, 2), Is.True, "1v2 → 2v1");
        }

        [Test]
        public void SwitchRefusedWhenItUnbalances()
        {
            Assert.That(TeamRules.CanSwitch(TeamId.Marketing, 3, 2), Is.False, "3v2 → 4v1");
            Assert.That(TeamRules.CanSwitch(TeamId.Accounts, 2, 2), Is.False, "2v2 → 1v3");
            Assert.That(TeamRules.CanSwitch(TeamId.None, 1, 1), Is.False);
        }

        [Test]
        public void SmallerTeamGetsOddTeamBonus()
        {
            Assert.That(TeamRules.Multiplier(2, 3, 1.25f), Is.EqualTo(1.25f));
            Assert.That(TeamRules.Multiplier(3, 2, 1.25f), Is.EqualTo(1f));
            Assert.That(TeamRules.Multiplier(2, 2, 1.25f), Is.EqualTo(1f));
            Assert.That(ScoreRules.Points(10, 1.25f), Is.EqualTo(13), "12.5 rounds up");
            Assert.That(ScoreRules.Points(15, 1f), Is.EqualTo(15));
        }

        // ---- P3.3 winner + tiebreaker

        [Test]
        public void MostPointsWins() =>
            Assert.That(ScoreRules.Winner(new ScoreRules.TeamResult(TeamId.Accounts, 30, 5, 100f),
                                          new ScoreRules.TeamResult(TeamId.Marketing, 25, 0, 10f)), Is.EqualTo(TeamId.Accounts));

        [Test]
        public void TieBrokenByFewerWarnings() =>
            Assert.That(ScoreRules.Winner(new ScoreRules.TeamResult(TeamId.Accounts, 20, 2, 10f),
                                          new ScoreRules.TeamResult(TeamId.Marketing, 20, 1, 300f)), Is.EqualTo(TeamId.Marketing));

        [Test]
        public void ThenByEarliestLastCompletion() =>
            Assert.That(ScoreRules.Winner(new ScoreRules.TeamResult(TeamId.Accounts, 20, 1, 250f),
                                          new ScoreRules.TeamResult(TeamId.Marketing, 20, 1, 300f)), Is.EqualTo(TeamId.Accounts));

        [Test]
        public void ExactTieIsADraw() =>
            Assert.That(ScoreRules.Winner(new ScoreRules.TeamResult(TeamId.Accounts, 0, 0, float.MaxValue),
                                          new ScoreRules.TeamResult(TeamId.Marketing, 0, 0, float.MaxValue)), Is.EqualTo(TeamId.None));

        // ---- P3.4 slacker lists

        private static readonly string[] Pool = { "nap", "fish", "copy", "stapler", "cake" };

        [Test]
        public void ListsHaveTheirSizeAndContestedIsShared()
        {
            SlackerListRules.Lists l = SlackerListRules.Deal(Pool, size: 3, contested: 1, new Random(1));
            Assert.That(l.Contested.Count, Is.EqualTo(1));
            Assert.That(l.Accounts.Count, Is.EqualTo(3));
            Assert.That(l.Marketing.Count, Is.EqualTo(3));
            Assert.That(l.Accounts, Has.No.Member(l.Contested[0]), "contested tasks aren't on private lists");
            Assert.That(l.Allows(TeamId.Accounts, l.Contested[0]) && l.Allows(TeamId.Marketing, l.Contested[0]), Is.True);
        }

        [Test]
        public void TinyPoolStillLeavesAPrivateTask()
        {
            SlackerListRules.Lists l = SlackerListRules.Deal(new[] { "nap", "fish" }, 3, 1, new Random(2));
            Assert.That(l.Contested.Count, Is.EqualTo(1));
            Assert.That(l.Accounts.Count, Is.EqualTo(1));
        }

        [Test]
        public void CompletedTaskIsReplaced()
        {
            SlackerListRules.Lists l = SlackerListRules.Deal(Pool, 3, 1, new Random(3));
            string done = l.Accounts[0];
            SlackerListRules.Complete(l, TeamId.Accounts, done, Pool, new Random(4));
            Assert.That(l.Accounts.Count, Is.EqualTo(3), "still a full list");
            Assert.That(l.Accounts[0], Is.Not.EqualTo(done), "a different task replaces it when possible");
        }

        [Test]
        public void ContestedTaskCanOnlyBeDoneOnce()
        {
            SlackerListRules.Lists l = SlackerListRules.Deal(Pool, 3, 1, new Random(5));
            string contested = l.Contested[0];
            SlackerListRules.Complete(l, TeamId.Marketing, contested, Pool, new Random(6));
            Assert.That(l.Allows(TeamId.Accounts, contested) && !l.Accounts.Contains(contested), Is.False, "gone for the other team too");
            Assert.That(l.Contested, Is.Empty);
        }

        [Test]
        public void RotationEveryTwoHours()
        {
            Assert.That(SlackerListRules.RotationIndex(9 * 60, 2), Is.EqualTo(0));
            Assert.That(SlackerListRules.RotationIndex(10 * 60 + 59, 2), Is.EqualTo(0));
            Assert.That(SlackerListRules.RotationIndex(11 * 60, 2), Is.EqualTo(1));
            Assert.That(SlackerListRules.RotationIndex(16 * 60 + 59, 2), Is.EqualTo(3));
        }

        // ---- P3.5 awards

        [Test]
        public void AwardsGoToTheRightPeople()
        {
            var players = new List<AwardRules.PlayerStats>
            {
                new AwardRules.PlayerStats { Name = "Ann", Naps = 3, TasksCompleted = 3 },
                new AwardRules.PlayerStats { Name = "Bob", Fish = 2, TasksCompleted = 2, Sightings = 1 },
                new AwardRules.PlayerStats { Name = "Cat" },
            };
            List<AwardRules.Award> awards = AwardRules.Compute(players);
            Assert.That(awards.First(a => a.Title == "Master Napper").Winner, Is.EqualTo("Ann"));
            Assert.That(awards.First(a => a.Title == "Fish Criminal").Winner, Is.EqualTo("Bob"));
            Assert.That(awards.First(a => a.Title == "Ghost").Winner, Is.EqualTo("Ann"), "most tasks, never seen");
            Assert.That(awards.First(a => a.Title == "Most Wanted").Winner, Is.EqualTo("—"), "nobody had warnings");
        }
    }
}
