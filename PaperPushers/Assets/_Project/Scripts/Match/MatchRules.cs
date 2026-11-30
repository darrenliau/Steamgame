using System;
using System.Collections.Generic;
using System.Linq;

namespace PaperPushers.Match
{
    public enum MatchPhase { Lobby = 0, Briefing = 1, Shift = 2, Results = 3 }

    public enum TeamId { None = 0, Accounts = 1, Marketing = 2 }

    /// <summary>Match state machine: Lobby → Briefing → Shift → Results → Lobby (PLAN P3.1).</summary>
    public static class MatchFlow
    {
        public static bool CanMove(MatchPhase from, MatchPhase to) =>
            (from, to) switch
            {
                (MatchPhase.Lobby, MatchPhase.Briefing) => true,
                (MatchPhase.Briefing, MatchPhase.Shift) => true,
                (MatchPhase.Shift, MatchPhase.Results) => true,
                (MatchPhase.Results, MatchPhase.Lobby) => true,
                // Abort back to the lobby from anywhere (host cancels / everyone left).
                (_, MatchPhase.Lobby) => from != MatchPhase.Lobby,
                _ => false,
            };
    }

    /// <summary>Shift clock maths: 09:00 → 17:00 over a configurable number of real seconds.</summary>
    public static class ShiftClockMath
    {
        public const int StartMinutes = 9 * 60;
        public const int EndMinutes = 17 * 60;
        public const int ShiftMinutes = EndMinutes - StartMinutes; // 480 in-game minutes

        /// <summary>In-game minutes since midnight after <paramref name="realSeconds"/> of a shift lasting <paramref name="shiftRealSeconds"/>.</summary>
        public static float MinutesOfDay(float realSeconds, float shiftRealSeconds)
        {
            if (shiftRealSeconds <= 0f)
                return EndMinutes;
            float t = Math.Max(0f, Math.Min(1f, realSeconds / shiftRealSeconds));
            return StartMinutes + t * ShiftMinutes;
        }

        public static int Hour(float minutesOfDay) => (int)(minutesOfDay / 60f);

        public static string Format(float minutesOfDay)
        {
            int m = (int)minutesOfDay;
            return $"{m / 60:00}:{m % 60:00}";
        }

        public static bool IsOver(float minutesOfDay) => minutesOfDay >= EndMinutes;

        /// <summary>Real seconds per in-game hour.</summary>
        public static float RealSecondsPerHour(float shiftRealSeconds) => shiftRealSeconds / 8f;
    }

    /// <summary>Team balancing (PLAN P3.2).</summary>
    public static class TeamRules
    {
        /// <summary>Which team a newcomer joins: the smaller one (Accounts on a tie).</summary>
        public static TeamId TeamForNewPlayer(int accounts, int marketing) =>
            marketing < accounts ? TeamId.Marketing : TeamId.Accounts;

        /// <summary>Re-split players evenly (lobby): alternate by join order.</summary>
        public static Dictionary<int, TeamId> Balance(IEnumerable<int> playerIdsInJoinOrder)
        {
            var result = new Dictionary<int, TeamId>();
            int i = 0;
            foreach (int id in playerIdsInJoinOrder)
                result[id] = i++ % 2 == 0 ? TeamId.Accounts : TeamId.Marketing;
            return result;
        }

        /// <summary>A lobby switch is allowed if teams end up differing by at most one player.</summary>
        public static bool CanSwitch(TeamId from, int accounts, int marketing)
        {
            if (from == TeamId.Accounts) { accounts--; marketing++; }
            else if (from == TeamId.Marketing) { marketing--; accounts++; }
            else return false;
            return Math.Abs(accounts - marketing) <= 1;
        }

        /// <summary>Score multiplier for a team: the smaller team gets the odd-team bonus.</summary>
        public static float Multiplier(int teamSize, int otherTeamSize, float oddTeamBonus) =>
            teamSize < otherTeamSize ? oddTeamBonus : 1f;

        public static TeamId Other(TeamId t) => t == TeamId.Accounts ? TeamId.Marketing : t == TeamId.Marketing ? TeamId.Accounts : TeamId.None;
    }

    /// <summary>Scoring and winner (PLAN P3.3; GDD §5 tiebreaker).</summary>
    public static class ScoreRules
    {
        public static int Points(int basePoints, float multiplier) =>
            (int)Math.Round(basePoints * multiplier, MidpointRounding.AwayFromZero);

        public readonly struct TeamResult
        {
            public readonly TeamId Team;
            public readonly int Score;
            public readonly int Warnings;
            /// <summary>Seconds into the shift of the team's last completed task (∞ if none).</summary>
            public readonly float LastCompletion;

            public TeamResult(TeamId team, int score, int warnings, float lastCompletion)
            {
                Team = team;
                Score = score;
                Warnings = warnings;
                LastCompletion = lastCompletion;
            }
        }

        /// <summary>Most points wins; tie → fewer warnings; tie → finished their last task first. None = draw.</summary>
        public static TeamId Winner(TeamResult a, TeamResult b)
        {
            if (a.Score != b.Score) return a.Score > b.Score ? a.Team : b.Team;
            if (a.Warnings != b.Warnings) return a.Warnings < b.Warnings ? a.Team : b.Team;
            if (Math.Abs(a.LastCompletion - b.LastCompletion) > 0.0001f) return a.LastCompletion < b.LastCompletion ? a.Team : b.Team;
            return TeamId.None;
        }
    }

    /// <summary>Getting caught by the Boss (PLAN P4.3; GDD §5.2).</summary>
    public static class PenaltyRules
    {
        /// <summary>The task's value; something without one (contraband, forbidden zone) costs the default.</summary>
        public static int PointsLost(int taskPoints, int defaultPoints) => taskPoints > 0 ? taskPoints : Math.Max(0, defaultPoints);

        /// <summary>Scores never go below zero.</summary>
        public static int Deduct(int score, int points) => Math.Max(0, score - Math.Max(0, points));

        /// <summary>This warning sends them to the HR meeting ("SEE ME IN MY OFFICE"). Warnings then reset.</summary>
        public static bool SendsToHr(int warningsAfterThisOne, int limit) => limit > 0 && warningsAfterThisOne >= limit;

        /// <summary>Snitch / distract cooldowns: ready when the shift clock has passed the stored time.</summary>
        public static bool Ready(float readyAtShiftSeconds, float nowShiftSeconds) => nowShiftSeconds >= readyAtShiftSeconds;
    }

    /// <summary>
    /// Slacker List rules (PLAN P3.4): each team gets <c>size</c> task ids of its own plus shared contested ones;
    /// completed tasks are replaced; contested tasks can be completed once per rotation.
    /// </summary>
    public static class SlackerListRules
    {
        public sealed class Lists
        {
            public readonly List<string> Accounts = new List<string>();
            public readonly List<string> Marketing = new List<string>();
            public readonly List<string> Contested = new List<string>();

            public List<string> For(TeamId t) => t == TeamId.Accounts ? Accounts : t == TeamId.Marketing ? Marketing : new List<string>();

            public bool Allows(TeamId team, string taskId) => Contested.Contains(taskId) || For(team).Contains(taskId);
        }

        /// <summary>Deal fresh lists from the task pool. Contested tasks are picked first and kept off the private lists.</summary>
        public static Lists Deal(IReadOnlyList<string> pool, int size, int contested, Random rng, IReadOnlyCollection<string> alwaysContested = null)
        {
            var lists = new Lists();
            List<string> shuffled = pool.Distinct().OrderBy(_ => rng.Next()).ToList();
            if (alwaysContested != null && contested > 0)
            {
                // Tasks that are contested by design (the one cake) go first.
                List<string> first = shuffled.Where(alwaysContested.Contains).ToList();
                shuffled = first.Concat(shuffled.Where(t => !alwaysContested.Contains(t))).ToList();
            }
            int c = Math.Min(contested, Math.Max(0, shuffled.Count - 1)); // keep at least one task for private lists
            lists.Contested.AddRange(shuffled.Take(c));
            List<string> rest = shuffled.Skip(c).ToList();
            // Private lists: each team draws from the rest independently (teams may share private tasks).
            lists.Accounts.AddRange(rest.OrderBy(_ => rng.Next()).Take(size));
            lists.Marketing.AddRange(rest.OrderBy(_ => rng.Next()).Take(size));
            return lists;
        }

        /// <summary>
        /// A team completed a task: it leaves that team's list (or the contested list, for both teams) and a
        /// replacement is drawn from tasks not already on that list. A completed contested task doesn't come back
        /// until the next rotation.
        /// </summary>
        public static void Complete(Lists lists, TeamId team, string taskId, IReadOnlyList<string> pool, Random rng)
        {
            if (lists.Contested.Remove(taskId))
                return;
            List<string> list = lists.For(team);
            int index = list.IndexOf(taskId);
            if (index < 0)
                return;
            list.RemoveAt(index);
            // The same task may come straight back if the pool is tiny; prefer anything else.
            List<string> candidates = pool.Where(p => !list.Contains(p) && !lists.Contested.Contains(p)).ToList();
            List<string> different = candidates.Where(p => p != taskId).ToList();
            List<string> choose = different.Count > 0 ? different : candidates;
            if (choose.Count > 0)
                list.Insert(index, choose[rng.Next(choose.Count)]);
        }

        /// <summary>Full rotation every N in-game hours since 09:00.</summary>
        public static int RotationIndex(float minutesOfDay, int hoursPerRotation) =>
            hoursPerRotation <= 0 ? 0 : (int)((minutesOfDay - ShiftClockMath.StartMinutes) / 60f) / hoursPerRotation;
    }

    /// <summary>End-of-shift awards (GDD §5: Master Napper, Most Wanted, Snitch of the Day, Ghost, Fish Criminal).</summary>
    public static class AwardRules
    {
        public sealed class PlayerStats
        {
            public string Name;
            public int Naps;
            public int Fish;
            public int Warnings;
            public int Snitches;
            public int Sightings;
            public int TasksCompleted;
        }

        public readonly struct Award
        {
            public readonly string Title;
            public readonly string Winner; // "—" when nobody qualifies
            public readonly string Detail;

            public Award(string title, string winner, string detail)
            {
                Title = title;
                Winner = winner;
                Detail = detail;
            }
        }

        public static List<Award> Compute(IReadOnlyCollection<PlayerStats> players)
        {
            return new List<Award>
            {
                Most(players, "Master Napper", p => p.Naps, "nap"),
                Most(players, "Most Wanted", p => p.Warnings, "warning"),
                Most(players, "Snitch of the Day", p => p.Snitches, "snitch"),
                Ghost(players),
                Most(players, "Fish Criminal", p => p.Fish, "fish"),
            };
        }

        private static Award Most(IReadOnlyCollection<PlayerStats> players, string title, Func<PlayerStats, int> stat, string unit)
        {
            PlayerStats best = players.Where(p => stat(p) > 0).OrderByDescending(stat).ThenBy(p => p.Name).FirstOrDefault();
            return best == null ? new Award(title, "—", $"no {Plural(0, unit)}") : new Award(title, best.Name, $"{stat(best)} {Plural(stat(best), unit)}");
        }

        private static string Plural(int n, string word) =>
            n == 1 || word == "fish" ? word : word.EndsWith("ch") ? word + "es" : word + "s";

        /// <summary>Ghost: did the most while never being seen by the Boss.</summary>
        private static Award Ghost(IReadOnlyCollection<PlayerStats> players)
        {
            PlayerStats best = players.Where(p => p.Sightings == 0 && p.TasksCompleted > 0)
                .OrderByDescending(p => p.TasksCompleted).ThenBy(p => p.Name).FirstOrDefault();
            return best == null ? new Award("Ghost", "—", "nobody stayed unseen") : new Award("Ghost", best.Name, $"{best.TasksCompleted} {Plural(best.TasksCompleted, "task")}, never seen");
        }
    }
}
