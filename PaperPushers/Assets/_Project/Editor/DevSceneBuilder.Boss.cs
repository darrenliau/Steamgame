using FishNet.Component.Transforming;
using FishNet.Object;
using PaperPushers.AI;
using PaperPushers.Interaction;
using PaperPushers.Match;
using PaperPushers.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Phase 4 content for the dev scene: the Boss tuning asset, the baked NavMesh, the networked Boss (route, senses,
    /// meter over his head), his forbidden office + HR spot, the snitch phones, the fire alarm / "ring the Boss" phone,
    /// and the Boss HUD.
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private const string BossDataDir = DataDir + "/Boss";
        private const string BossProfilePath = BossDataDir + "/Boss.asset";
        private const string NavMeshPath = ScenesDir + "/Office_PaperclipCo_NavMesh.asset";

        private static BossProfile _bossProfile;
        private static Transform _hrSpot;
        private static Transform _bossHome;

        // The Boss's desk (behind it, facing the door) and his patrol route through every room.
        private static readonly Vector3 BossHome = new Vector3(-15f, 0f, 13.4f);
        private static readonly (string name, Vector3 position)[] BossRoute =
        {
            ("OpenPlan_NW", new Vector3(-13f, 0f, 4f)),
            ("SupplyCloset", new Vector3(-17.5f, 0f, -12f)),
            ("Copier", new Vector3(-8f, 0f, -11.2f)),
            ("Reception", new Vector3(0f, 0f, -9.5f)),
            ("BreakRoom", new Vector3(14f, 0f, -8.5f)),
            ("MeetingRoom", new Vector3(13f, 0f, 7.5f)),
            ("Marketing", new Vector3(2f, 0f, -1.5f)),
            ("Accounts", new Vector3(-8f, 0f, -1.5f)),
            ("BossDesk", BossHome),
        };

        /// <summary>Creates Data/Boss/Boss.asset if missing. Never overwrites — designers tune it.</summary>
        private static BossProfile EnsureBossProfile()
        {
            if (!AssetDatabase.IsValidFolder(BossDataDir))
                AssetDatabase.CreateFolder(DataDir, "Boss");
            var existing = AssetDatabase.LoadAssetAtPath<BossProfile>(BossProfilePath);
            if (existing != null)
                return existing;
            var profile = ScriptableObject.CreateInstance<BossProfile>();
            AssetDatabase.CreateAsset(profile, BossProfilePath);
            return profile;
        }

        /// <summary>Things in the office the Boss cares about: his forbidden office, the HR spot, phones, the fire alarm.</summary>
        private static void BuildBossProps()
        {
            Transform parent = new GameObject("BossProps").transform;

            var zone = new GameObject("ForbiddenZone_BossOffice");
            zone.transform.SetParent(parent, false);
            zone.transform.position = new Vector3(-15f, 1.5f, 11f);
            ForbiddenZone fz = zone.AddComponent<ForbiddenZone>();
            SetProperty(fz, "size", p => p.vector3Value = new Vector3(9.7f, 3f, 7.7f));
            SetProperty(fz, "label", p => p.stringValue = "Boss's office");

            _hrSpot = new GameObject("HrMeetingSpot").transform;
            _hrSpot.SetParent(parent, false);
            _hrSpot.SetPositionAndRotation(new Vector3(-18.3f, 0.08f, 9f), Quaternion.Euler(0f, 90f, 0f));
            Sign(parent, "HR", new Vector3(-18.3f, 2.4f, 7.2f));

            _bossHome = new GameObject("BossHome").transform;
            _bossHome.SetParent(parent, false);
            _bossHome.SetPositionAndRotation(BossHome, Quaternion.Euler(0f, 180f, 0f));

            // Snitch phones, one on a desk in each team's area.
            SnitchPhoneAt(parent, "Phone_Accounts", new Vector3(-12.5f, 0.82f, -4.1f));
            SnitchPhoneAt(parent, "Phone_Marketing", new Vector3(4.5f, 0.82f, -4.1f));

            // Fire alarm by the copier: the Boss goes to the entrance (fire assembly point) for a while.
            var assembly = new GameObject("FireAssemblyPoint").transform;
            assembly.SetParent(parent, false);
            assembly.position = new Vector3(0f, 0f, -14f);
            GameObject alarm = Box("FireAlarm", parent, new Vector3(-5f, 1.4f, -14.8f), new Vector3(0.3f, 0.4f, 0.12f), "Button");
            Distractor(alarm, "Pull the Fire Alarm", "FIRE ALARM! The Boss goes outside to check.", assembly, 12f);
            StandPoint(alarm.transform, new Vector3(-5f, 0.08f, -13.6f), 180f);

            // Reception phone: ring the Boss's line, and he walks back to his desk to answer.
            GameObject call = Box("ReceptionPhone", parent, new Vector3(1.4f, 1.06f, -12.1f), new Vector3(0.25f, 0.12f, 0.2f), "Tech");
            Distractor(call, "Ring the Boss's phone", "The Boss's phone is ringing! He heads back to his office.", _bossHome, 10f);
            StandPoint(call.transform, new Vector3(1.4f, 0.08f, -10.9f), 180f);
        }

        private static void SnitchPhoneAt(Transform parent, string name, Vector3 position)
        {
            GameObject phone = Box(name, parent, position, new Vector3(0.25f, 0.12f, 0.2f), "Tech");
            phone.isStatic = false;
            phone.AddComponent<NetworkObject>();
            phone.AddComponent<SnitchPhone>();
            StandPoint(phone.transform, new Vector3(position.x, 0.08f, position.z - 0.9f), 0f);
        }

        private static void Distractor(GameObject go, string verb, string announcement, Transform destination, float seconds)
        {
            go.isStatic = false;
            go.AddComponent<NetworkObject>();
            BossDistractor d = go.AddComponent<BossDistractor>();
            SetProperty(d, "verb", p => p.stringValue = verb);
            SetProperty(d, "announcement", p => p.stringValue = announcement);
            SetProperty(d, "destination", p => p.objectReferenceValue = destination);
            SetProperty(d, "seconds", p => p.floatValue = seconds);
        }

        /// <summary>Bake the walkable floor from every collider in the office (run before the Boss exists).</summary>
        private static void BakeNavMesh()
        {
            GameObject office = GameObject.Find("Office");
            var surface = office.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            int arms = LayerMask.NameToLayer(Player.FirstPersonView.ArmsLayerName);
            surface.layerMask = ~((arms >= 0 ? 1 << arms : 0) | (1 << 5));
            surface.BuildNavMesh();
            if (surface.navMeshData == null)
            {
                Debug.LogError("[Setup] NavMesh bake produced nothing — the Boss can't walk.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null)
                AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            EditorUtility.SetDirty(surface);
            Debug.Log($"[Setup] NavMesh baked → {NavMeshPath}");
        }

        private static void BuildBoss()
        {
            var boss = new GameObject("Boss");
            boss.transform.SetPositionAndRotation(BossHome, Quaternion.Euler(0f, 180f, 0f));
            CharacterRigBuilder.Result human = CharacterRigBuilder.BuildHumanVisual(boss.transform, _bossController, boss: true);

            CapsuleCollider body = boss.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0f, 0.9f, 0f);
            body.radius = 0.35f;
            body.height = 1.8f;

            NavMeshAgent agent = boss.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f;
            agent.height = 1.8f;
            agent.speed = _bossProfile.patrolSpeed;
            agent.angularSpeed = 300f;
            agent.acceleration = 10f;
            agent.stoppingDistance = 0.25f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            // Networking: host moves him, NetworkTransform shows everyone.
            boss.AddComponent<NetworkObject>();
            boss.AddComponent<NetworkTransform>();

            BossPerception perception = boss.AddComponent<BossPerception>();
            BossAI ai = boss.AddComponent<BossAI>();
            SetProperty(ai, "profile", p => p.objectReferenceValue = _bossProfile);
            SetProperty(ai, "agent", p => p.objectReferenceValue = agent);
            SetProperty(ai, "perception", p => p.objectReferenceValue = perception);
            SetProperty(ai, "characterAnimator", p => p.objectReferenceValue = human.Animator);
            SetProperty(ai, "appearance", p => p.objectReferenceValue = human.Appearance);
            SetProperty(ai, "home", p => p.objectReferenceValue = _bossHome);

            Transform route = new GameObject("BossRoute").transform;
            var points = new Object[BossRoute.Length];
            for (int i = 0; i < BossRoute.Length; i++)
            {
                Transform t = new GameObject($"Waypoint_{i}_{BossRoute[i].name}").transform;
                t.SetParent(route, false);
                t.position = BossRoute[i].position;
                points[i] = t;
            }
            SetArray(ai, "waypoints", points);

            BuildBossOverhead(boss.transform, ai);
        }

        /// <summary>"?" / "!" and the suspicion meter floating over his head, turned to face whoever's looking.</summary>
        private static void BuildBossOverhead(Transform boss, BossAI ai)
        {
            const float width = 0.8f;
            Transform holder = new GameObject("Overhead").transform;
            holder.SetParent(boss, false);
            holder.localPosition = new Vector3(0f, 2.35f, 0f);
            holder.gameObject.AddComponent<Billboard>();

            TextMesh icon = CreateText("Icon", holder, new Vector3(0f, 0.38f, 0f), "!", 0.09f, Color.red);
            icon.fontStyle = FontStyle.Bold;
            icon.gameObject.SetActive(false);

            GameObject meter = new GameObject("Meter");
            meter.transform.SetParent(holder, false);
            GameObject back = Box("MeterBack", meter.transform, Vector3.zero, new Vector3(width, 0.09f, 0.02f), "BarBack", keepCollider: false);
            GameObject fill = Box("MeterFill", meter.transform, new Vector3(0f, 0f, -0.02f), new Vector3(width, 0.06f, 0.02f), "BarFill", keepCollider: false);
            back.isStatic = false;
            fill.isStatic = false;
            meter.SetActive(false);

            BossOverheadView view = holder.gameObject.AddComponent<BossOverheadView>();
            SetProperty(view, "boss", p => p.objectReferenceValue = ai);
            SetProperty(view, "icon", p => p.objectReferenceValue = icon);
            SetProperty(view, "meter", p => p.objectReferenceValue = meter);
            SetProperty(view, "fill", p => p.objectReferenceValue = fill.transform);
            SetProperty(view, "barWidth", p => p.floatValue = width);
        }

        /// <summary>Caught banner, warnings / HR countdown, Look Busy hint.</summary>
        private static void BuildBossHud(Transform hud)
        {
            UnityEngine.UI.Text banner = UiText("BossBanner", hud, new Vector2(0f, 70f), new Vector2(1150f, 120f), 36, new Color(1f, 0.35f, 0.3f));
            UnityEngine.UI.Text status = UiText("BossStatus", hud, new Vector2(0f, -300f), new Vector2(700f, 44f), 28, new Color(1f, 0.55f, 0.45f));
            UnityEngine.UI.Text hint = UiText("LookBusyHint", hud, new Vector2(0f, -122f), new Vector2(600f, 36f), 22, new Color(0.85f, 0.9f, 1f));
            BossAlertsHud view = hud.gameObject.AddComponent<BossAlertsHud>();
            SetProperty(view, "bannerText", p => p.objectReferenceValue = banner);
            SetProperty(view, "statusText", p => p.objectReferenceValue = status);
            SetProperty(view, "hintText", p => p.objectReferenceValue = hint);
        }

        private static void AddPenaltySystem(GameObject match, AwardTracker awards)
        {
            PenaltySystem penalties = match.AddComponent<PenaltySystem>();
            SetProperty(penalties, "profile", p => p.objectReferenceValue = _bossProfile);
            SetProperty(penalties, "hrSpot", p => p.objectReferenceValue = _hrSpot);
            SetProperty(penalties, "awards", p => p.objectReferenceValue = awards);
        }
    }
}
