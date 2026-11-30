using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Match;
using PaperPushers.Tasks;
using UnityEditor;

namespace PaperPushers.Tests
{
    /// <summary>P7.1: the eight forbidden tasks as data, team-owned stations, rival items and the contested cake.</summary>
    public class TaskSetTests
    {
        private static readonly string[] Expected =
            { "power_nap", "microwave_fish", "photocopy_face", "steal_stapler", "eat_cake", "sneak_pizza", "arcade_pc", "sticky_prank" };

        private static List<TaskDefinition> LoadAll() =>
            AssetDatabase.FindAssets("t:TaskDefinition", new[] { "Assets/_Project/Data/Tasks" })
                .Select(g => AssetDatabase.LoadAssetAtPath<TaskDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToList();

        [Test]
        public void AllEightTasksExistAreForbiddenAndValid()
        {
            List<TaskDefinition> tasks = LoadAll();
            foreach (string id in Expected)
            {
                TaskDefinition t = tasks.FirstOrDefault(x => x.Id == id);
                Assert.That(t, Is.Not.Null, $"{id} asset (run Build Dev Scene)");
                Assert.That(t.IsForbidden, Is.True, id);
                var errors = new List<string>();
                Assert.That(t.Validate(errors), Is.True, $"{id}: {string.Join("; ", errors)}");
                Assert.That(t.Points, Is.GreaterThan(0));
            }
            Assert.That(tasks.Select(t => t.Steps[0].Station).Distinct().Count(), Is.EqualTo(tasks.Count),
                "one task per kind of station (a station offers the task that starts there)");
        }

        [Test]
        public void RiskMatchesReward()
        {
            Dictionary<string, TaskDefinition> t = LoadAll().ToDictionary(x => x.Id);
            Assert.That(t["sneak_pizza"].Steps[0].PlayersRequired, Is.EqualTo(2), "pizza needs two");
            Assert.That(t["sneak_pizza"].Points, Is.GreaterThan(t["power_nap"].Points));
            Assert.That(t["steal_stapler"].Points, Is.GreaterThan(t["arcade_pc"].Points));
            Assert.That(t["photocopy_face"].CompletionEffect, Is.Not.Null, "the copier flashes");
            Assert.That(t["sticky_prank"].CompletionEffect, Is.Not.Null, "the desk gets covered in notes");
            Assert.That(t["eat_cake"].AlwaysContested, Is.True);
        }

        [Test]
        public void TeamRules_OwnStashRivalStaplerRivalDesk()
        {
            TeamId A = TeamId.Accounts, M = TeamId.Marketing, N = TeamId.None;
            // Steal the Stapler: your own stash, the other team's stapler.
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.OwnTeam, true, A, A, M), Is.True);
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.OwnTeam, true, A, A, A), Is.False, "your own stapler doesn't count");
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.OwnTeam, true, A, M, M), Is.False, "not their stash");
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.OwnTeam, true, N, A, M), Is.False, "no team, no stash");
            // Sticky-Note Prank: only the rival's desk.
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.RivalTeam, false, A, M, N), Is.True);
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.RivalTeam, false, A, A, N), Is.False);
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.RivalTeam, false, A, N, N), Is.False);
            // Everything else: anywhere.
            Assert.That(TaskDefinition.TeamRulesAllow(StationTeamRule.Any, false, N, N, N), Is.True);
        }

        [Test]
        public void Lists_CakeIsAlwaysContested()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                SlackerListRules.Lists lists = SlackerListRules.Deal(Expected, 3, 1, new System.Random(seed), new[] { "eat_cake" });
                Assert.That(lists.Contested, Is.EqualTo(new[] { "eat_cake" }), $"seed {seed}");
                Assert.That(lists.Accounts, Does.Not.Contain("eat_cake"));
                Assert.That(lists.Accounts.Count, Is.EqualTo(3));
            }
            SlackerListRules.Lists none = SlackerListRules.Deal(new[] { "power_nap", "microwave_fish" }, 3, 1, new System.Random(1), new[] { "eat_cake" });
            Assert.That(none.Contested.Count, Is.EqualTo(1), "cake not in the pool: a random task is contested instead");
        }
    }
}
