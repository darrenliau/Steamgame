using System;
using FishNet.Object;
using PaperPushers.AI;
using PaperPushers.Interaction;
using PaperPushers.Player;
using PaperPushers.Tasks;
using PaperPushers.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Phase 2 content for the dev scene: item data + networked item prefabs (fish, cake, red stapler, pizza
    /// box), the stink cloud, the Microwave Fish task, and the fridge / cake stand / pizza delivery / stapler
    /// spawners and the microwave station. Data assets are created only if missing (designers may tune them);
    /// prefabs and scene objects are regenerated every time.
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private const string ItemsDataDir = DataDir + "/Items";
        private const string ItemPrefabsDir = PrefabsDir + "/Items";
        private const string EffectPrefabsDir = PrefabsDir + "/Effects";
        private const string MicrowaveFishPath = TasksDataDir + "/MicrowaveFish.asset";

        private static NetworkItem _fishPrefab, _cakePrefab, _staplerPrefab, _pizzaPrefab;
        private static NetworkObject _stinkPrefab;
        private static TaskDefinition _microwaveFish;

        /// <summary>Called before FishNet's prefab refresh so the new prefabs get registered.</summary>
        private static void BuildItemContent()
        {
            foreach (string dir in new[] { ItemsDataDir, ItemPrefabsDir, EffectPrefabsDir })
            {
                if (!AssetDatabase.IsValidFolder(dir))
                    AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(dir).Replace('\\', '/'), System.IO.Path.GetFileName(dir));
            }

            CreateMaterial("Fish", new Color(0.45f, 0.56f, 0.64f), DefaultShader());
            CreateMaterial("Frosting", new Color(0.98f, 0.62f, 0.78f), DefaultShader());
            CreateMaterial("Sponge", new Color(0.96f, 0.88f, 0.70f), DefaultShader());

            ItemDefinition fish = EnsureItem("Fish", "fish", "Fish", ItemFlags.Contraband | ItemFlags.Smelly);
            ItemDefinition cake = EnsureItem("Cake", "cake", "Cake", ItemFlags.Contraband);
            ItemDefinition stapler = EnsureItem("RedStapler", "red_stapler", "Red Stapler", ItemFlags.Contraband);
            ItemDefinition pizza = EnsureItem("PizzaBox", "pizza_box", "Pizza Box", ItemFlags.Contraband | ItemFlags.Heavy);

            _fishPrefab = BuildItemPrefab("Item_Fish", fish, new Vector3(0.16f, 0.13f, 0.55f), 1f, v =>
            {
                Part(v, PrimitiveType.Capsule, "Body", new Vector3(0f, 0f, 0.02f), new Vector3(0.13f, 0.22f, 0.1f), "Fish", Quaternion.Euler(90f, 0f, 0f));
                Part(v, PrimitiveType.Cube, "Tail", new Vector3(0f, 0f, -0.24f), new Vector3(0.02f, 0.13f, 0.09f), "Fish", Quaternion.Euler(45f, 0f, 0f));
                Part(v, PrimitiveType.Sphere, "Eye_L", new Vector3(0.045f, 0.02f, 0.17f), Vector3.one * 0.025f, "Player_Nose", Quaternion.identity);
                Part(v, PrimitiveType.Sphere, "Eye_R", new Vector3(-0.045f, 0.02f, 0.17f), Vector3.one * 0.025f, "Player_Nose", Quaternion.identity);
            });
            _cakePrefab = BuildItemPrefab("Item_Cake", cake, new Vector3(0.32f, 0.2f, 0.32f), 1f, v =>
            {
                Part(v, PrimitiveType.Cylinder, "Sponge", new Vector3(0f, -0.04f, 0f), new Vector3(0.3f, 0.05f, 0.3f), "Sponge", Quaternion.identity);
                Part(v, PrimitiveType.Cylinder, "Frosting", new Vector3(0f, 0.035f, 0f), new Vector3(0.3f, 0.03f, 0.3f), "Frosting", Quaternion.identity);
                Part(v, PrimitiveType.Sphere, "Cherry", new Vector3(0f, 0.09f, 0f), Vector3.one * 0.05f, "Button", Quaternion.identity);
            });
            _staplerPrefab = BuildItemPrefab("Item_RedStapler", stapler, new Vector3(0.09f, 0.08f, 0.26f), 0.5f, v =>
            {
                Part(v, PrimitiveType.Cube, "Base", new Vector3(0f, -0.02f, 0f), new Vector3(0.08f, 0.025f, 0.25f), "Button", Quaternion.identity);
                Part(v, PrimitiveType.Cube, "Top", new Vector3(0f, 0.015f, 0.005f), new Vector3(0.07f, 0.035f, 0.23f), "Button", Quaternion.Euler(-4f, 0f, 0f));
            });
            _pizzaPrefab = BuildItemPrefab("Item_PizzaBox", pizza, new Vector3(0.9f, 0.1f, 0.9f), 6f, v =>
            {
                Part(v, PrimitiveType.Cube, "Box", Vector3.zero, new Vector3(0.9f, 0.1f, 0.9f), "Cardboard", Quaternion.identity);
                Part(v, PrimitiveType.Cube, "Logo", new Vector3(0f, 0.051f, 0f), new Vector3(0.3f, 0.002f, 0.3f), "Button", Quaternion.identity);
            });
            BuildConfettiPrefab(); // P7.3
            _stinkPrefab = BuildStinkPrefab();
            _microwaveFish = EnsureMicrowaveFishTask(fish, _stinkPrefab);
            BuildTaskContent(cake, stapler, pizza); // P7.1
        }

        // ------------------------------------------------------------------ data

        private static ItemDefinition EnsureItem(string file, string id, string displayName, ItemFlags flags)
        {
            string path = $"{ItemsDataDir}/{file}.asset";
            ItemDefinition existing = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (existing != null)
                return existing;
            ItemDefinition def = ItemDefinition.Create(id, displayName, flags);
            AssetDatabase.CreateAsset(def, path);
            return def;
        }

        private static TaskDefinition EnsureMicrowaveFishTask(ItemDefinition fish, NetworkObject stink)
        {
            TaskDefinition existing = AssetDatabase.LoadAssetAtPath<TaskDefinition>(MicrowaveFishPath);
            if (existing != null)
                return existing;
            TaskDefinition def = TaskDefinition.Create(
                id: "microwave_fish", displayName: "Microwave Fish", points: 15, isForbidden: true,
                noise: new NoiseProfile(NoiseType.Ding, 0.35f, 2f), workPose: PoseType.Working,
                new TaskStep(StationType.Microwave, holdDuration: 2.5f, requiredItem: fish, consumeItem: true),
                new TaskStep(StationType.Microwave, holdDuration: 10f, automatic: true))
                .WithCompletionEffect(stink);
            AssetDatabase.CreateAsset(def, MicrowaveFishPath);
            return def;
        }

        // ------------------------------------------------------------------ prefabs

        private static NetworkItem BuildItemPrefab(string name, ItemDefinition def, Vector3 colliderSize, float mass, Action<Transform> buildVisual)
        {
            var root = new GameObject(name);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            buildVisual(visual);

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.size = colliderSize;
            Rigidbody body = root.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            TextMesh label = CreateText("Label", root.transform, new Vector3(0f, colliderSize.y * 0.5f + 0.18f, 0f), def.DisplayName, 0.012f, new Color(0.1f, 0.1f, 0.15f));
            label.gameObject.AddComponent<Billboard>();

            root.AddComponent<NetworkObject>();
            NetworkItem item = root.AddComponent<NetworkItem>();
            SetProperty(item, "definition", p => p.objectReferenceValue = def);
            SetProperty(item, "label", p => p.objectReferenceValue = label);
            root.GetComponent<NetworkObject>().SetSceneId(0);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{ItemPrefabsDir}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkItem>();
        }

        private static NetworkObject BuildStinkPrefab()
        {
            Material green = CreateTransparentMaterial("StinkCloud", new Color(0.45f, 0.80f, 0.20f, 0.33f));
            var root = new GameObject("StinkZone");
            var cloud = new GameObject("Cloud").transform;
            cloud.SetParent(root.transform, false);
            cloud.localPosition = new Vector3(0f, 0.6f, 0f);
            Puff(cloud, Vector3.zero, 2.2f, green);
            Puff(cloud, new Vector3(0.9f, 0.3f, 0.2f), 1.4f, green);
            Puff(cloud, new Vector3(-0.8f, 0.4f, -0.3f), 1.5f, green);
            Puff(cloud, new Vector3(0.1f, 0.9f, 0.6f), 1.2f, green);
            AddStinkParticles(root); // P7.3

            root.AddComponent<NetworkObject>();
            StinkZone zone = root.AddComponent<StinkZone>();
            SetProperty(zone, "cloud", p => p.objectReferenceValue = cloud);
            root.GetComponent<NetworkObject>().SetSceneId(0);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{EffectPrefabsDir}/StinkZone.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        private static void Puff(Transform parent, Vector3 pos, float size, Material mat)
        {
            GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(s.GetComponent<Collider>());
            s.name = "Puff";
            s.transform.SetParent(parent, false);
            s.transform.localPosition = pos;
            s.transform.localScale = Vector3.one * size;
            var r = s.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static Material CreateTransparentMaterial(string name, Color colour)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Shader shader = Shader.Find("Legacy Shaders/Transparent/Diffuse");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.color = colour;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, string material, Quaternion rotation)
        {
            GameObject go = Primitive(type, name, parent, pos, scale, material, keepCollider: false);
            go.transform.localRotation = rotation;
        }

        // ------------------------------------------------------------------ scene

        private static void BuildItemStations(Transform parent)
        {
            // Microwave (TaskStation): Microwave Fish.
            GameObject microwave = Box("Microwave", parent, new Vector3(19.2f, 1.08f, -9f), new Vector3(0.6f, 0.35f, 0.45f), "Tech");
            microwave.isStatic = false;
            microwave.AddComponent<NetworkObject>();
            TaskStation station = microwave.AddComponent<TaskStation>();
            SetProperty(station, "stationType", p => p.intValue = (int)StationType.Microwave);
            SetProperty(station, "displayName", p => p.stringValue = "Microwave");
            StandPoint(microwave.transform, new Vector3(17.9f, 0.08f, -9f), 90f);
            BuildProgressView(parent, station, new Vector3(19.2f, 1.75f, -9f));

            // Fridge: take a fish (into your hands).
            GameObject fridge = Box("Fridge", parent, new Vector3(19.2f, 1f, -14f), new Vector3(1.2f, 2f, 1.2f), "Kitchen");
            fridge.isStatic = false;
            Spawner(fridge, ItemSpawner.SpawnMode.OnUse, _fishPrefab, maxAlive: 3, verb: "Take");
            StandPoint(fridge.transform, new Vector3(17.6f, 0.08f, -14f), 90f);

            // Cake stand on the break-room table ("DO NOT EAT").
            GameObject stand = Box("CakeStand", parent, new Vector3(14f, 0.9f, -11f), new Vector3(0.6f, 0.3f, 0.6f), "Kitchen");
            stand.isStatic = false;
            Spawner(stand, ItemSpawner.SpawnMode.OnUse, _cakePrefab, maxAlive: 1, verb: "Take");
            StandPoint(stand.transform, new Vector3(14f, 0.08f, -9.3f), 180f);

            // Pizza delivery onto the reception desk every 25 s (needs two to carry).
            var delivery = new GameObject("PizzaDelivery");
            delivery.transform.SetParent(parent, false);
            delivery.transform.position = new Vector3(0f, 1.07f, -11.95f);
            Spawner(delivery, ItemSpawner.SpawnMode.Timed, _pizzaPrefab, maxAlive: 1, verb: "Take", interval: 25f, spawnPoint: delivery.transform);
            NamedStandPoint(delivery.transform, "StandPointA", new Vector3(-0.4f, 0.08f, -10.75f), 180f);
            NamedStandPoint(delivery.transform, "StandPointB", new Vector3(0.4f, 0.08f, -10.75f), 180f);

            // Each team's prized red stapler sits on one of its desks (P7.1 "Steal the Stapler"); a stolen one comes back
            // 30 s after it's stashed.
            StaplerSpot(parent, "StaplerSpot_Accounts", new Vector3(-12f, 0.82f, 0.9f), Match.TeamId.Accounts);
            StaplerSpot(parent, "StaplerSpot_Marketing", new Vector3(4f, 0.82f, 0.9f), Match.TeamId.Marketing);
        }

        private static void StaplerSpot(Transform parent, string name, Vector3 position, Match.TeamId team)
        {
            var spot = new GameObject(name);
            spot.transform.SetParent(parent, false);
            spot.transform.position = position;
            Spawner(spot, ItemSpawner.SpawnMode.Timed, _staplerPrefab, maxAlive: 1, verb: "Take", interval: 30f, spawnPoint: spot.transform);
            SetProperty(spot.GetComponent<ItemSpawner>(), "team", p => p.enumValueIndex = (int)team);
        }

        private static void Spawner(GameObject go, ItemSpawner.SpawnMode mode, NetworkItem prefab, int maxAlive, string verb,
            float interval = 20f, Transform spawnPoint = null)
        {
            go.AddComponent<NetworkObject>();
            ItemSpawner spawner = go.AddComponent<ItemSpawner>();
            SetProperty(spawner, "mode", p => p.enumValueIndex = (int)mode);
            SetProperty(spawner, "itemPrefab", p => p.objectReferenceValue = prefab);
            SetProperty(spawner, "maxAlive", p => p.intValue = maxAlive);
            SetProperty(spawner, "interval", p => p.floatValue = interval);
            SetProperty(spawner, "verb", p => p.stringValue = verb);
            if (spawnPoint != null)
                SetProperty(spawner, "spawnPoint", p => p.objectReferenceValue = spawnPoint);
        }

        private static void NamedStandPoint(Transform target, string name, Vector3 worldPosition, float yaw)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(target, false);
            t.SetPositionAndRotation(worldPosition, Quaternion.Euler(0f, yaw, 0f));
        }
    }
}
