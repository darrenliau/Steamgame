using System.Collections.Generic;
using System.Linq;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Match
{
    /// <summary>Host: counts per-player stats during a shift for the end-of-shift awards (PLAN P3.5).</summary>
    public class AwardTracker : MonoBehaviour
    {
        private readonly Dictionary<int, AwardRules.PlayerStats> _stats = new Dictionary<int, AwardRules.PlayerStats>();

        public void ServerReset() => _stats.Clear();

        public AwardRules.PlayerStats Stats(int clientId)
        {
            if (!_stats.TryGetValue(clientId, out AwardRules.PlayerStats s))
            {
                s = new AwardRules.PlayerStats { Name = NameOf(clientId) };
                _stats[clientId] = s;
            }
            return s;
        }

        /// <summary>A player finished a task (task id decides which award it counts towards).</summary>
        public void ServerRecordTask(int clientId, string taskId)
        {
            AwardRules.PlayerStats s = Stats(clientId);
            s.TasksCompleted++;
            if (taskId == "power_nap") s.Naps++;
            if (taskId == "microwave_fish") s.Fish++;
        }

        /// <summary>Boss (P4.3–4.5): a warning (Most Wanted), a snitch, or being seen slacking (breaks Ghost).</summary>
        public void ServerRecordWarning(int clientId) => Stats(clientId).Warnings++;
        public void ServerRecordSnitch(int clientId) => Stats(clientId).Snitches++;
        public void ServerRecordSighting(int clientId) => Stats(clientId).Sightings++;

        public List<AwardRules.Award> Compute()
        {
            foreach (KeyValuePair<int, AwardRules.PlayerStats> kv in _stats)
                kv.Value.Name = NameOf(kv.Key); // names may have arrived after the first stat
            return AwardRules.Compute(_stats.Values.ToList());
        }

        private static string NameOf(int clientId)
        {
            foreach (PlayerIdentity p in Object.FindObjectsByType<PlayerIdentity>())
            {
                if (p.OwnerId == clientId && !string.IsNullOrEmpty(p.DisplayName))
                    return p.DisplayName;
            }
            return $"Worker #{clientId}";
        }
    }
}
