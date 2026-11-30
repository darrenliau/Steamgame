using System;
using FishNet.Object;
using PaperPushers.AI;
using PaperPushers.Interaction;
using PaperPushers.Match;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// P7.1 forbidden task set (GDD §5.2): Photocopy Your Face, Steal the Stapler, Eat the "DO NOT EAT" Cake (contested),
    /// Sneak in Pizza (two people), Arcade on the Work PC, Sticky-Note Prank — task data, completion effects, and the
    /// stations in the office (some belong to a team). Task assets are only created if missing (designers tune them).
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private static TaskDefinition _photocopy, _stealStapler, _eatCake, _sneakPizza, _arcade, _stickyPrank;
        private static NetworkObject _flashPrefab, _stickyPrefab;

        private static TaskDefinition[] AllTasks => new[] { _powerNap, _microwaveFish, _photocopy, _stealStapler, _eatCake, _sneakPizza, _arcade, _stickyPrank };

        private static void BuildTaskContent(ItemDefinition cake, ItemDefinition stapler, ItemDefinition pizza)
        {
            _flashPrefab = BuildFlashPrefab();
            _stickyPrefab = BuildStickyNotesPrefab();

            _photocopy = EnsureTask("PhotocopyFace", () => TaskDefinition.Create("photocopy_face", "Photocopy Your Face", 15, true,
                new NoiseProfile(NoiseType.Flash, 0.35f, 1.5f), PoseType.Sitting,
                new TaskStep(StationType.Copier, holdDuration: 4f)).WithCompletionEffect(_flashPrefab));

            _stealStapler = EnsureTask("StealStapler", () => TaskDefinition.Create("steal_stapler", "Steal the Stapler", 25, true,
                default, PoseType.Working,
                new TaskStep(StationType.Stash, holdDuration: 2f, requiredItem: stapler, consumeItem: true))
                .WithTeamRules(StationTeamRule.OwnTeam, rivalItem: true));

            _eatCake = EnsureTask("EatCake", () => TaskDefinition.Create("eat_cake", "Eat the \"DO NOT EAT\" Cake", 20, true,
                new NoiseProfile(NoiseType.Chatter, 0.25f, 2f), PoseType.Working,
                new TaskStep(StationType.CakeTable, holdDuration: 6f, requiredItem: cake, consumeItem: true)).AsContested());

            _sneakPizza = EnsureTask("SneakPizza", () => TaskDefinition.Create("sneak_pizza", "Sneak in Pizza", 30, true,
                default, PoseType.Working,
                new TaskStep(StationType.PizzaDrop, holdDuration: 2f, playersRequired: 2, requiredItem: pizza, consumeItem: true))
                .WithTeamRules(StationTeamRule.OwnTeam));

            _arcade = EnsureTask("ArcadePc", () => TaskDefinition.Create("arcade_pc", "Arcade on the Work PC", 15, true,
                new NoiseProfile(NoiseType.Chatter, 0.12f, 3f), PoseType.Working,
                new TaskStep(StationType.Desk, holdDuration: 8f)));

            _stickyPrank = EnsureTask("StickyPrank", () => TaskDefinition.Create("sticky_prank", "Sticky-Note Prank", 15, true,
                new NoiseProfile(NoiseType.Chatter, 0.15f, 2f), PoseType.Working,
                new TaskStep(StationType.PrankDesk, holdDuration: 6f)).WithTeamRules(StationTeamRule.RivalTeam).WithCompletionEffect(_stickyPrefab));
        }

        private static TaskDefinition EnsureTask(string file, Func<TaskDefinition> create)
        {
            string path = $"{TasksDataDir}/{file}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TaskDefinition>(path);
            if (existing != null)
                return existing;
            TaskDefinition def = create();
            AssetDatabase.CreateAsset(def, path);
            return def;
        }

        // ------------------------------------------------------------------ effects

        /// <summary>The copier's flash: a bright light that fades in half a second (and the Boss notices).</summary>
        private static NetworkObject BuildFlashPrefab()
        {
            var root = new GameObject("CopierFlash");
            var lightGo = new GameObject("Flash");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 7f;
            light.intensity = 8f;
            light.color = new Color(0.85f, 0.92f, 1f);
            root.AddComponent<NetworkObject>();
            TimedEffect effect = root.AddComponent<TimedEffect>();
            SetProperty(effect, "lifetime", p => p.floatValue = 1.5f);
            SetProperty(effect, "flash", p => p.objectReferenceValue = light);
            SetProperty(effect, "flashSeconds", p => p.floatValue = 0.6f);
            SetProperty(effect, "noiseType", p => p.enumValueIndex = (int)NoiseType.Flash);
            SetProperty(effect, "noiseLoudness", p => p.floatValue = 0.7f);
            return SaveEffectPrefab(root);
        }

        /// <summary>A desk covered in sticky notes for a minute and a half.</summary>
        private static NetworkObject BuildStickyNotesPrefab()
        {
            CreateMaterial("StickyYellow", new Color(1f, 0.92f, 0.35f), DefaultShader());
            CreateMaterial("StickyPink", new Color(1f, 0.6f, 0.78f), DefaultShader());
            var root = new GameObject("StickyNotes");
            var rng = new System.Random(5);
            for (int i = 0; i < 18; i++)
            {
                var pos = new Vector3((float)rng.NextDouble() * 1.3f - 0.65f, 0.03f + i * 0.001f, (float)rng.NextDouble() * 0.6f - 0.3f);
                Part(root.transform, PrimitiveType.Cube, $"Note_{i}", pos, new Vector3(0.09f, 0.003f, 0.09f),
                    i % 3 == 0 ? "StickyPink" : "StickyYellow", Quaternion.Euler(0f, (float)rng.NextDouble() * 60f - 30f, 0f));
            }
            // A couple stuck on the monitor too.
            Part(root.transform, PrimitiveType.Cube, "Note_Monitor_1", new Vector3(-0.15f, 0.35f, 0.17f), new Vector3(0.09f, 0.09f, 0.003f), "StickyYellow", Quaternion.identity);
            Part(root.transform, PrimitiveType.Cube, "Note_Monitor_2", new Vector3(0.1f, 0.3f, 0.17f), new Vector3(0.09f, 0.09f, 0.003f), "StickyPink", Quaternion.Euler(0f, 0f, 12f));
            root.AddComponent<NetworkObject>();
            TimedEffect effect = root.AddComponent<TimedEffect>();
            SetProperty(effect, "lifetime", p => p.floatValue = 90f);
            return SaveEffectPrefab(root);
        }

        private static NetworkObject SaveEffectPrefab(GameObject root)
        {
            root.GetComponent<NetworkObject>().SetSceneId(0);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{EffectPrefabsDir}/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        // ------------------------------------------------------------------ stations

        private static void BuildTaskStations(Transform parent)
        {
            // Photocopy Your Face: the copier by reception.
            GameObject copier = GameObject.Find("Office/Copier");
            if (copier != null)
            {
                MakeStation(copier, StationType.Copier, "Copier", TeamId.None);
                StandPoint(copier.transform, new Vector3(-8f, 0.08f, -11.7f), 180f);
                BuildProgressView(parent, copier.GetComponent<TaskStation>(), new Vector3(-8f, 1.9f, -13f));
            }

            // Arcade on the Work PC: one monitor in each team's area.
            ArcadePc(parent, "Office/OpenPlan/Monitor_1_1", new Vector3(-8f, 0.08f, 0.05f));
            ArcadePc(parent, "Office/OpenPlan/Monitor_1_3", new Vector3(0f, 0.08f, 0.05f));

            // Steal the Stapler: each team's stash drawer.
            TeamStation(parent, "StaplerStash_Accounts", StationType.Stash, "stash drawer", TeamId.Accounts,
                new Vector3(-13.6f, 0.35f, -1.5f), new Vector3(0.5f, 0.7f, 0.5f), "Tech", new Vector3(-12.7f, 0.08f, -1.5f), -90f);
            TeamStation(parent, "StaplerStash_Marketing", StationType.Stash, "stash drawer", TeamId.Marketing,
                new Vector3(5.6f, 0.35f, -1.5f), new Vector3(0.5f, 0.7f, 0.5f), "Tech", new Vector3(4.7f, 0.08f, -1.5f), 90f);

            // Sneak in Pizza: a low table in each team's area (two people deliver together).
            TaskStation accountsDrop = TeamStation(parent, "PizzaDrop_Accounts", StationType.PizzaDrop, "pizza table", TeamId.Accounts,
                new Vector3(-9.5f, 0.2f, -5.6f), new Vector3(1.2f, 0.4f, 0.8f), "Desk", new Vector3(-9.9f, 0.08f, -6.6f), 0f);
            NamedStandPoint(accountsDrop.transform, "StandPointB", new Vector3(-9.1f, 0.08f, -6.6f), 0f);
            TaskStation marketingDrop = TeamStation(parent, "PizzaDrop_Marketing", StationType.PizzaDrop, "pizza table", TeamId.Marketing,
                new Vector3(2.5f, 0.2f, -5.6f), new Vector3(1.2f, 0.4f, 0.8f), "Desk", new Vector3(2.1f, 0.08f, -6.6f), 0f);
            NamedStandPoint(marketingDrop.transform, "StandPointB", new Vector3(2.9f, 0.08f, -6.6f), 0f);

            // Sticky-Note Prank: a desk top in each team's area (you prank the other team's).
            TeamStation(parent, "PrankDesk_Accounts", StationType.PrankDesk, "desk", TeamId.Accounts,
                new Vector3(-8f, 0.765f, -4f), new Vector3(1.5f, 0.03f, 0.7f), "Desk", new Vector3(-8f, 0.08f, -5.1f), 0f);
            TeamStation(parent, "PrankDesk_Marketing", StationType.PrankDesk, "desk", TeamId.Marketing,
                new Vector3(0f, 0.765f, -4f), new Vector3(1.5f, 0.03f, 0.7f), "Desk", new Vector3(0f, 0.08f, -5.1f), 0f);

            // Eat the cake: a plate at the break-room table.
            TeamStation(parent, "CakePlate", StationType.CakeTable, "break table", TeamId.None,
                new Vector3(14.6f, 0.77f, -11.6f), new Vector3(0.4f, 0.03f, 0.4f), "Kitchen", new Vector3(14.6f, 0.08f, -12.7f), 0f);
        }

        private static void ArcadePc(Transform parent, string path, Vector3 stand)
        {
            GameObject monitor = GameObject.Find(path);
            if (monitor == null)
            {
                Debug.LogError($"[Setup] {path} not found — no Arcade PC there.");
                return;
            }
            MakeStation(monitor, StationType.Desk, "Work PC", TeamId.None);
            StandPoint(monitor.transform, stand, 0f);
            BuildProgressView(parent, monitor.GetComponent<TaskStation>(), monitor.transform.position + Vector3.up * 0.75f);
        }

        private static TaskStation TeamStation(Transform parent, string name, StationType type, string label, TeamId team,
            Vector3 position, Vector3 size, string material, Vector3 stand, float standYaw)
        {
            GameObject go = Box(name, parent, position, size, material);
            TaskStation station = MakeStation(go, type, label, team);
            StandPoint(go.transform, stand, standYaw);
            BuildProgressView(parent, station, position + Vector3.up * 1.2f);
            return station;
        }

        private static TaskStation MakeStation(GameObject go, StationType type, string label, TeamId team)
        {
            go.isStatic = false;
            go.AddComponent<NetworkObject>();
            TaskStation station = go.AddComponent<TaskStation>();
            SetProperty(station, "stationType", p => p.intValue = (int)type);
            SetProperty(station, "displayName", p => p.stringValue = label);
            SetProperty(station, "owner", p => p.enumValueIndex = (int)team);
            return station;
        }
    }
}
