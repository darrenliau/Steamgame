using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet.Component.Spawning;
using FishNet.Component.Transforming;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Transporting;
using FishNet.Object;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using PaperPushers.AI;
using PaperPushers.Interaction;
using PaperPushers.Networking;
using PaperPushers.Platform;
using PaperPushers.Player;
using PaperPushers.Tasks;
using PaperPushers.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SteamTransport = FishySteamworks.FishySteamworks;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Generates everything needed for milestones 1–3 (docs/SETUP.md):
    /// materials, the networked Player prefab, a greybox office scene and a fully wired NetworkManager.
    /// Safe to re-run: it overwrites the generated assets.
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private const string Root = "Assets/_Project";
        private const string MaterialsDir = Root + "/Materials";
        private const string PrefabsDir = Root + "/Prefabs";
        private const string ScenesDir = Root + "/Scenes";
        private const string DataDir = Root + "/Data";
        private const string TasksDataDir = DataDir + "/Tasks";
        private const string PowerNapPath = TasksDataDir + "/PowerNap.asset";
        private const string PlayerPrefabPath = PrefabsDir + "/Player.prefab";
        private const string ScenePath = ScenesDir + "/Office_PaperclipCo.unity";
        private const int MaxPlayers = 10;

        private static Font _font;
        private static Material _fontMaterial;
        private static TaskDefinition _powerNap;
        private static UnityEditor.Animations.AnimatorController _humanController;
        private static AnimatorOverrideController _bossController;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        [MenuItem("Paper Pushers/Setup/Build Dev Scene", priority = 0)]
        public static void BuildDevScene()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Rebuild dev scene?",
                    $"This overwrites:\n• {ScenePath}\n• {PlayerPrefabPath}\n• generated materials\n\nContinue?",
                    "Rebuild", "Cancel"))
                return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Build();
        }

        /// <summary>
        /// Command-line entry point (no dialogs). Exits with code 1 if any [Setup] error was logged:
        /// Unity.exe -batchmode -nographics -projectPath PaperPushers -executeMethod PaperPushers.EditorTools.DevSceneBuilder.BuildDevSceneBatch -logFile -
        /// </summary>
        public static void BuildDevSceneBatch()
        {
            int setupErrors = 0;
            void Count(string message, string stackTrace, LogType type)
            {
                if ((type == LogType.Error || type == LogType.Exception) && message.StartsWith("[Setup]"))
                    setupErrors++;
            }

            Application.logMessageReceived += Count;
            try
            {
                Build();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                setupErrors++;
            }
            finally
            {
                Application.logMessageReceived -= Count;
            }

            if (Application.isBatchMode)
                EditorApplication.Exit(setupErrors == 0 ? 0 : 1);
        }

        private static void Build()
        {
            try
            {
                EditorUtility.DisplayProgressBar("Paper Pushers", "Configuring project…", 0.1f);
                ConfigurePlayerSettings();
                EnsureFolders();
                LoadFont();

                EditorUtility.DisplayProgressBar("Paper Pushers", "Creating materials…", 0.2f);
                CreateMaterials();
                _powerNap = EnsurePowerNapTask();

                EditorUtility.DisplayProgressBar("Paper Pushers", "Building character animation…", 0.3f);
                _humanController = CharacterRigBuilder.BuildController();
                _bossController = CharacterRigBuilder.BuildBossOverride(_humanController);

                // New, still-unsaved scene: building the prefab here means FishNet doesn't assign
                // the temporary Player object a scene id (which would break spawning).
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

                EditorUtility.DisplayProgressBar("Paper Pushers", "Building Player prefab…", 0.4f);
                NetworkObject playerPrefab = BuildPlayerPrefab();

                EditorUtility.DisplayProgressBar("Paper Pushers", "Building items…", 0.45f);
                BuildItemContent();

                EditorUtility.DisplayProgressBar("Paper Pushers", "Refreshing FishNet prefabs…", 0.5f);
                // Register the new Player prefab in FishNet's DefaultPrefabObjects before wiring the NetworkManager.
                if (!EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs"))
                    Debug.LogWarning("[Setup] Couldn't run FishNet's 'Refresh Default Prefabs' menu — run it manually if spawning fails.");

                EditorUtility.DisplayProgressBar("Paper Pushers", "Building office scene…", 0.7f);
                BuildScene(scene, playerPrefab);

                AssetDatabase.SaveAssets();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Debug.Log($"[Setup] Done. Open {ScenePath}, press Play, then click 'Host' in the Dev Menu.");
        }

        // ------------------------------------------------------------------ project

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "Paper Pushers Team";
            PlayerSettings.productName = "Paper Pushers";
            PlayerSettings.runInBackground = true;           // essential when testing several instances
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.visibleInBackground = true;
        }

        private static void EnsureFolders()
        {
            foreach (string dir in new[] { MaterialsDir, PrefabsDir, ScenesDir, DataDir, TasksDataDir })
            {
                if (AssetDatabase.IsValidFolder(dir))
                    continue;
                string parent = Path.GetDirectoryName(dir).Replace('\\', '/');
                AssetDatabase.CreateFolder(parent, Path.GetFileName(dir));
            }
        }

        private static void LoadFont()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _fontMaterial = _font != null ? _font.material : null;
        }

        // ------------------------------------------------------------------ materials

        private static void CreateMaterials()
        {
            Materials.Clear();
            Shader shader = DefaultShader();
            CreateMaterial("Floor", new Color(0.72f, 0.74f, 0.72f), shader);
            CreateMaterial("Wall", new Color(0.95f, 0.94f, 0.90f), shader);
            CreateMaterial("Desk", new Color(0.62f, 0.47f, 0.32f), shader);
            CreateMaterial("Tech", new Color(0.22f, 0.25f, 0.30f), shader);
            CreateMaterial("Carpet", new Color(0.35f, 0.45f, 0.60f), shader);
            CreateMaterial("Kitchen", new Color(0.85f, 0.88f, 0.90f), shader);
            CreateMaterial("Boss", new Color(0.55f, 0.15f, 0.15f), shader);
            CreateMaterial("Player_Body", Color.white, shader);   // tinted per player at runtime
            CreateMaterial("Player_Nose", new Color(0.15f, 0.15f, 0.15f), shader);
            CreateMaterial("Button", new Color(0.85f, 0.18f, 0.15f), shader);
            CreateMaterial("Cardboard", new Color(0.76f, 0.60f, 0.40f), shader);
            CreateMaterial("BarBack", new Color(0.12f, 0.12f, 0.14f), shader);
            CreateMaterial("BarFill", new Color(0.35f, 0.85f, 0.40f), shader);

            // Depth-tested, front-face-only text for signs and name tags (see WorldText.shader).
            Shader textShader = Shader.Find("PaperPushers/World Text");
            if (textShader == null || _font == null)
            {
                Debug.LogError("[Setup] 'PaperPushers/World Text' shader or the built-in font is missing — signs will use Unity's default text material.");
                return;
            }
            CreateMaterial("WorldText", Color.white, textShader);
            Materials["WorldText"].mainTexture = _font.material.mainTexture;
            EditorUtility.SetDirty(Materials["WorldText"]);
            _fontMaterial = Materials["WorldText"];
        }

        /// <summary>The default lit shader of whatever render pipeline is active (Standard or URP Lit).</summary>
        private static Shader DefaultShader()
        {
            GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Shader shader = probe.GetComponent<Renderer>().sharedMaterial.shader;
            Object.DestroyImmediate(probe);
            return shader;
        }

        private static void CreateMaterial(string name, Color colour, Shader shader)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { color = colour };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
                mat.color = colour;
                EditorUtility.SetDirty(mat);
            }
            Materials[name] = mat;
        }

        // ------------------------------------------------------------------ player prefab

        private static NetworkObject BuildPlayerPrefab()
        {
            GameObject root = new GameObject("Player");

            CharacterController cc = root.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1f, 0f);
            cc.height = 2f;
            cc.radius = 0.4f;
            cc.stepOffset = 0.35f;

            // Human body (stylised low-poly, humanoid-animated). Poses and actions are animations driven by
            // CharacterAnimator; the collider and camera don't move with them.
            GameObject visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            CharacterRigBuilder.Result human = CharacterRigBuilder.BuildHumanVisual(visual.transform, _humanController, boss: false);

            GameObject pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.6f, 0f);

            GameObject camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(pivot.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 75f;
            camGo.AddComponent<AudioListener>();
            camGo.tag = "MainCamera"; // only the owner's camera is ever active
            camGo.SetActive(false);

            TextMesh nameTag = CreateText("NameTag", root.transform, new Vector3(0f, 2.35f, 0f), "Worker", 0.045f, Color.white);

            // Networking — NetworkObject first so FishNet doesn't auto-add a second one.
            root.AddComponent<NetworkObject>();
            NetworkTransform nt = root.AddComponent<NetworkTransform>();
            SetProperty(nt, "_clientAuthoritative", p => p.boolValue = true);

            PlayerController controller = root.AddComponent<PlayerController>();
            SetProperty(controller, "cameraPivot", p => p.objectReferenceValue = pivot.transform);
            SetProperty(controller, "playerCamera", p => p.objectReferenceValue = cam);
            SetArray(controller, "bodyRenderers", human.Renderers.Cast<Object>().ToArray());

            PlayerIdentity identity = root.AddComponent<PlayerIdentity>();
            SetProperty(identity, "nameTag", p => p.objectReferenceValue = nameTag);
            SetArray(identity, "tintedRenderers"); // CharacterAppearance handles colours now

            Interactor interactor = root.AddComponent<Interactor>();
            SetProperty(interactor, "eye", p => p.objectReferenceValue = pivot.transform);

            root.AddComponent<PlayerPose>(); // no "visual" tilt: the Animator plays the pose

            // P2.1: carrying (items sit at the hand socket in front of the chest).
            var handSocket = new GameObject("HandSocket").transform;
            handSocket.SetParent(root.transform, false);
            handSocket.localPosition = new Vector3(0f, 1.15f, 0.5f);
            CarrySystem carry = root.AddComponent<CarrySystem>();
            SetProperty(carry, "handSocket", p => p.objectReferenceValue = handSocket);

            // P7.3b: first-person body — arms-only viewmodel under the camera + head hiding / eye camera.
            int armsLayer = CharacterRigBuilder.EnsureArmsLayer();
            CharacterRigBuilder.ViewmodelResult vm = CharacterRigBuilder.BuildViewmodel(cam, _humanController, armsLayer);
            FirstPersonView fpv = root.AddComponent<FirstPersonView>();
            SetProperty(fpv, "controller", p => p.objectReferenceValue = controller);
            SetProperty(fpv, "appearance", p => p.objectReferenceValue = human.Appearance);
            SetProperty(fpv, "characterAnimator", p => p.objectReferenceValue = human.Animator);
            SetProperty(fpv, "viewmodelCamera", p => p.objectReferenceValue = vm.OverlayCamera);
            SetProperty(fpv, "viewmodelRoot", p => p.objectReferenceValue = vm.Root);
            SetArray(fpv, "viewmodelBodies", vm.Bodies);
            SetArray(fpv, "viewmodelRenderers", vm.Renderers);
            SetProperty(fpv, "viewmodelHandSocket", p => p.objectReferenceValue = vm.HandSocket);

            // Spawned prefabs must never carry a scene id, or FishNet treats every copy as a scene object.
            root.GetComponent<NetworkObject>().SetSceneId(0);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        // ------------------------------------------------------------------ scene

        private static void BuildScene(Scene scene, NetworkObject playerPrefab)
        {

            // Overview camera shown before you connect (PlayerController swaps it for the player camera).
            Camera overview = Camera.main;
            if (overview != null)
            {
                overview.transform.SetPositionAndRotation(new Vector3(0f, 24f, -27f), Quaternion.Euler(48f, 0f, 0f));
                overview.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
            }

            BuildOffice();
            BuildInteractables();
            BuildBossStandIn();
            Transform[] spawns = BuildSpawnPoints();
            BuildNetworking(playerPrefab, spawns);
            BuildMatch();
            BuildHomeZones();
            BuildHud();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            // Scene NetworkObjects (stations, buttons) need scene ids, which need the scene's saved path.
            AssignSceneIds(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        /// <summary>
        /// Runs FishNet's scene-id generator. It's internal and normally triggered by an editor callback that
        /// doesn't fire for a scene built and saved in one go (batch mode), leaving ids at 0 — and scene objects
        /// with id 0 never sync. Same as Fish-Networking → Utility → Reserialize NetworkObjects → Scenes.
        /// </summary>
        private static void AssignSceneIds(Scene scene)
        {
            var method = typeof(NetworkObject).GetMethod("CreateSceneId",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                null, new[] { typeof(Scene), typeof(bool), typeof(int).MakeByRefType() }, null);
            if (method == null)
            {
                Debug.LogError("[Setup] FishNet's NetworkObject.CreateSceneId(Scene, bool, out int) wasn't found (FishNet version changed?). " +
                               "Run Fish-Networking → Utility → Reserialize NetworkObjects → Scenes by hand.");
                return;
            }
            object[] args = { scene, true, 0 };
            method.Invoke(null, args);
            Debug.Log($"[Setup] Assigned scene ids to {args[2]} NetworkObject(s).");

            foreach (GameObject rootGo in scene.GetRootGameObjects())
            {
                foreach (NetworkObject nob in rootGo.GetComponentsInChildren<NetworkObject>(true))
                {
                    if (!nob.IsSceneObject)
                        Debug.LogError($"[Setup] {nob.name} still has no scene id — it won't sync.");
                }
            }
        }

        /// <summary>Greybox of "Paperclip &amp; Co." (GDD §12): open plan, meeting room, boss office, break room, supply closet.</summary>
        private static void BuildOffice()
        {
            Transform office = new GameObject("Office").transform;

            // Shell: 40 × 30 m floor, 3 m walls.
            Box("Floor", office, new Vector3(0f, -0.1f, 0f), new Vector3(40f, 0.2f, 30f), "Floor");
            WallAlongX(office, 15f, -20f, 20f);   // north
            WallAlongX(office, -15f, -20f, -2f);  // south (with entrance gap)
            WallAlongX(office, -15f, 2f, 20f);
            WallAlongZ(office, -20f, -15f, 15f);  // west
            WallAlongZ(office, 20f, -15f, 15f);   // east

            // Open-plan desks (2 rows × 5) with monitors.
            Transform desks = new GameObject("OpenPlan").transform;
            desks.SetParent(office, false);
            float[] rows = { -4f, 1f };
            for (int r = 0; r < rows.Length; r++)
            {
                for (int c = 0; c < 5; c++)
                {
                    float x = -12f + c * 4f;
                    Box($"Desk_{r}_{c}", desks, new Vector3(x, 0.375f, rows[r]), new Vector3(1.6f, 0.75f, 0.8f), "Desk");
                    Box($"Monitor_{r}_{c}", desks, new Vector3(x, 0.95f, rows[r] + 0.2f), new Vector3(0.6f, 0.4f, 0.05f), "Tech");
                }
            }

            // Meeting room (north-east) with a door gap.
            Transform meeting = Room(office, "MeetingRoom");
            WallAlongX(meeting, 5f, 8f, 12f);
            WallAlongX(meeting, 5f, 14f, 20f);
            WallAlongZ(meeting, 8f, 5f, 15f);
            Box("Carpet", meeting, new Vector3(14f, 0.01f, 10f), new Vector3(11.6f, 0.02f, 9.6f), "Carpet", keepCollider: false);
            Box("MeetingTable", meeting, new Vector3(14f, 0.375f, 10f), new Vector3(4f, 0.75f, 2f), "Desk");
            Box("Projector", meeting, new Vector3(19.7f, 1.6f, 10f), new Vector3(0.1f, 1.5f, 2.5f), "Tech");
            Sign(meeting, "MEETING ROOM", new Vector3(13f, 3.3f, 5f));

            // Boss office (north-west).
            Transform boss = Room(office, "BossOffice");
            WallAlongX(boss, 7f, -20f, -14f);
            WallAlongX(boss, 7f, -12f, -10f);
            WallAlongZ(boss, -10f, 7f, 15f);
            Box("BossDesk", boss, new Vector3(-15f, 0.4f, 12f), new Vector3(3f, 0.8f, 1.2f), "Boss");
            Sign(boss, "THE BOSS", new Vector3(-13f, 3.3f, 7f));

            // Break room (south-east): fridge + microwave for future forbidden tasks.
            Transform breakRoom = Room(office, "BreakRoom");
            WallAlongX(breakRoom, -6f, 10f, 13f);
            WallAlongX(breakRoom, -6f, 15f, 20f);
            WallAlongZ(breakRoom, 10f, -15f, -6f);
            Box("Counter", breakRoom, new Vector3(19.2f, 0.45f, -10.5f), new Vector3(1.2f, 0.9f, 6f), "Kitchen");
            // Fridge (fish) and microwave are networked interactables: see DevSceneBuilder.Items.cs.
            Box("BreakTable", breakRoom, new Vector3(14f, 0.375f, -11f), new Vector3(2f, 0.75f, 2f), "Desk");
            Sign(breakRoom, "BREAK ROOM", new Vector3(14f, 3.3f, -6f));

            // Supply closet (south-west): a good napping spot.
            Transform closet = Room(office, "SupplyCloset");
            WallAlongX(closet, -10f, -20f, -18f);
            WallAlongX(closet, -10f, -16.5f, -15f);
            WallAlongZ(closet, -15f, -15f, -10f);
            Box("Shelves", closet, new Vector3(-19.5f, 1f, -12.5f), new Vector3(0.8f, 2f, 4f), "Desk");
            Sign(closet, "SUPPLIES", new Vector3(-17.25f, 3.3f, -10f));

            // Reception + copier.
            Box("ReceptionDesk", office, new Vector3(0f, 0.5f, -12f), new Vector3(4f, 1f, 1f), "Desk");
            Box("Copier", office, new Vector3(-8f, 0.6f, -13f), new Vector3(1.2f, 1.2f, 0.8f), "Tech");
            Sign(office, "PAPERCLIP & CO.", new Vector3(0f, 2.6f, -14.8f));
        }

        private static Transform[] BuildSpawnPoints()
        {
            Transform parent = new GameObject("SpawnPoints").transform;
            Transform[] spawns = new Transform[MaxPlayers];
            Vector3 centre = new Vector3(0f, 0.05f, -8f);
            for (int i = 0; i < MaxPlayers; i++)
            {
                float angle = i * Mathf.PI * 2f / MaxPlayers;
                Transform t = new GameObject($"SpawnPoint_{i + 1}").transform;
                t.SetParent(parent, false);
                t.position = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.5f;
                t.rotation = Quaternion.LookRotation(Vector3.forward); // face into the office
                spawns[i] = t;
            }
            return spawns;
        }

        private static void BuildNetworking(NetworkObject playerPrefab, Transform[] spawns)
        {
            GameObject nmGo = new GameObject("NetworkManager");
            NetworkManager networkManager = nmGo.AddComponent<NetworkManager>();
            // FishNet only auto-assigns this for saved scenes; ours isn't saved yet, so do it explicitly.
            AssignSpawnablePrefabs(networkManager);

            Tugboat tugboat = nmGo.AddComponent<Tugboat>();
            SteamTransport steam = nmGo.AddComponent<SteamTransport>();
            SetProperty(steam, "_peerToPeer", p => p.boolValue = true); // use the Steam relay
            Multipass multipass = nmGo.AddComponent<Multipass>();
            SetArray(multipass, "_transports", tugboat, steam);

            TransportManager transportManager = nmGo.GetComponent<TransportManager>();
            if (transportManager == null)
                transportManager = nmGo.AddComponent<TransportManager>();
            SetProperty(transportManager, "Transport", p => p.objectReferenceValue = multipass);

            PlayerSpawner spawner = nmGo.AddComponent<PlayerSpawner>();
            spawner.SetPlayerPrefab(playerPrefab);
            spawner.Spawns = spawns;
            EditorUtility.SetDirty(spawner);

            ConnectionManager connection = nmGo.AddComponent<ConnectionManager>();
            SetProperty(connection, "networkManager", p => p.objectReferenceValue = networkManager);
            SetProperty(connection, "multipass", p => p.objectReferenceValue = multipass);
            SetProperty(connection, "localTransport", p => p.objectReferenceValue = tugboat);
            SetProperty(connection, "steamTransport", p => p.objectReferenceValue = steam);

            nmGo.AddComponent<DevMenu>();

            TaskSystem tasks = nmGo.AddComponent<TaskSystem>();
            SetArray(tasks, "availableTasks", new Object[] { _powerNap, _microwaveFish }.Where(t => t != null).ToArray());

            GameObject steamGo = new GameObject("Steam");
            steamGo.AddComponent<SteamBootstrap>();
            steamGo.AddComponent<SteamLobby>();
        }

        // ------------------------------------------------------------------ data (P1)

        /// <summary>Creates Data/Tasks/PowerNap.asset if missing. Never overwrites — designers may have tuned it.</summary>
        private static TaskDefinition EnsurePowerNapTask()
        {
            TaskDefinition existing = AssetDatabase.LoadAssetAtPath<TaskDefinition>(PowerNapPath);
            if (existing != null)
                return existing;

            TaskDefinition def = TaskDefinition.Create(
                id: "power_nap", displayName: "Power Nap", points: 10, isForbidden: true,
                noise: new NoiseProfile(NoiseType.Snore, 0.4f, 2f), workPose: PoseType.Sleeping,
                new TaskStep(StationType.Closet, holdDuration: 8f));
            AssetDatabase.CreateAsset(def, PowerNapPath);
            return def;
        }

        // ------------------------------------------------------------------ interactables (P1)

        private static void BuildInteractables()
        {
            Transform parent = new GameObject("Interactables").transform;

            // P1.1 Test Button near spawn: logs on the host when used.
            GameObject button = Box("TestButton", parent, new Vector3(-4.5f, 0.55f, -9f), new Vector3(0.6f, 1.1f, 0.6f), "Button");
            button.isStatic = false;
            button.AddComponent<NetworkObject>();
            DebugInteractable debug = button.AddComponent<DebugInteractable>();
            TextMesh counter = CreateText("TestButton_Label", parent, new Vector3(-4.5f, 1.55f, -9f), "Test Button", 0.03f, new Color(0.1f, 0.1f, 0.15f));
            counter.gameObject.AddComponent<Billboard>();
            SetProperty(debug, "counterText", p => p.objectReferenceValue = counter);
            StandPoint(button.transform, new Vector3(-4.5f, 0.08f, -7.9f), 180f);

            // P1.4 Power Nap spot: a cardboard box fort in the supply closet.
            GameObject fort = Box("NapSpot_BoxFort", parent, new Vector3(-16.2f, 0.4f, -14f), new Vector3(1.4f, 0.8f, 1f), "Cardboard");
            fort.isStatic = false;
            fort.AddComponent<NetworkObject>();
            TaskStation station = fort.AddComponent<TaskStation>();
            SetProperty(station, "stationType", p => p.intValue = (int)StationType.Closet);
            SetProperty(station, "displayName", p => p.stringValue = "Box Fort");
            StandPoint(fort.transform, new Vector3(-16.2f, 0.08f, -12.3f), 180f);
            BuildProgressView(parent, station, new Vector3(-16.2f, 1.7f, -14f));

            // P2: items, spawners and the microwave station.
            BuildItemStations(parent);
        }

        /// <summary>
        /// TEMPORARY (until P4.1's networked BossAI): the Boss walks a route from his office into the open plan,
        /// lecturing and pointing at stops. Not networked or collidable.
        /// </summary>
        private static void BuildBossStandIn()
        {
            var boss = new GameObject("Boss (stand-in)");
            boss.transform.SetPositionAndRotation(new Vector3(-16.5f, 0f, 9.5f), Quaternion.Euler(0f, 180f, 0f));
            CharacterRigBuilder.Result human = CharacterRigBuilder.BuildHumanVisual(boss.transform, _bossController, boss: true);
            BossStandIn standIn = boss.AddComponent<BossStandIn>();
            SetProperty(standIn, "characterAnimator", p => p.objectReferenceValue = human.Animator);
            SetProperty(standIn, "appearance", p => p.objectReferenceValue = human.Appearance);

            var stops = new (Vector3 pos, BossStandIn.StopAction action, float seconds)[]
            {
                (new Vector3(-16.5f, 0f, 9.5f), BossStandIn.StopAction.Talk, 4f),   // on the phone at his desk
                (new Vector3(-13f, 0f, 8.5f), BossStandIn.StopAction.Idle, 0.5f),
                (new Vector3(-13f, 0f, 3.5f), BossStandIn.StopAction.Point, 2f),    // "YOU. My office."
                (new Vector3(-6f, 0f, 3f), BossStandIn.StopAction.Talk, 4f),        // lecturing the open plan
                (new Vector3(-13f, 0f, 3.5f), BossStandIn.StopAction.Idle, 0.5f),
                (new Vector3(-13f, 0f, 8.5f), BossStandIn.StopAction.Idle, 0.5f),
            };
            SetProperty(standIn, "route", p =>
            {
                p.arraySize = stops.Length;
                for (int i = 0; i < stops.Length; i++)
                {
                    SerializedProperty e = p.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("position").vector3Value = stops[i].pos;
                    e.FindPropertyRelative("action").enumValueIndex = (int)stops[i].action;
                    e.FindPropertyRelative("seconds").floatValue = stops[i].seconds;
                }
            });
        }

        /// <summary>Where bots/tests stand to use something (child named "StandPoint", facing it).</summary>
        private static void StandPoint(Transform target, Vector3 worldPosition, float yaw)
        {
            Transform t = new GameObject("StandPoint").transform;
            t.SetParent(target, false);
            t.SetPositionAndRotation(worldPosition, Quaternion.Euler(0f, yaw, 0f));
        }

        private static void BuildProgressView(Transform parent, TaskStation station, Vector3 position)
        {
            const float width = 1f;
            Transform holder = new GameObject($"{station.name}_ProgressView").transform;
            holder.SetParent(parent, false);
            holder.position = position;

            GameObject display = new GameObject("Display");
            display.transform.SetParent(holder, false);
            TextMesh label = CreateText("Label", display.transform, new Vector3(0f, 0.18f, 0f), "Task", 0.025f, new Color(0.1f, 0.1f, 0.15f));
            GameObject back = Box("BarBack", display.transform, Vector3.zero, new Vector3(width, 0.09f, 0.02f), "BarBack", keepCollider: false);
            GameObject fill = Box("BarFill", display.transform, new Vector3(0f, 0f, -0.02f), new Vector3(width, 0.06f, 0.02f), "BarFill", keepCollider: false);
            back.isStatic = false;
            fill.isStatic = false;
            display.SetActive(false);

            StationProgressView view = holder.gameObject.AddComponent<StationProgressView>();
            SetProperty(view, "station", p => p.objectReferenceValue = station);
            SetProperty(view, "root", p => p.objectReferenceValue = display);
            SetProperty(view, "label", p => p.objectReferenceValue = label);
            SetProperty(view, "fill", p => p.objectReferenceValue = fill.transform);
            SetProperty(view, "barWidth", p => p.floatValue = width);
        }

        // ------------------------------------------------------------------ HUD (P1)

        private static void BuildHud()
        {
            var hud = new GameObject("HUD", typeof(RectTransform));
            Canvas canvas = hud.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // switched to Screen Space – Camera at runtime
            var scaler = hud.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            Sprite knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

            UnityEngine.UI.Image crosshair = UiImage("Crosshair", hud.transform, knob, new Vector2(0f, 0f), new Vector2(6f, 6f), new Color(1f, 1f, 1f, 0.7f));
            crosshair.raycastTarget = false;

            UnityEngine.UI.Image ring = UiImage("ProgressRing", hud.transform, knob, Vector2.zero, new Vector2(70f, 70f), new Color(0.35f, 0.85f, 0.40f, 0.9f));
            ring.type = UnityEngine.UI.Image.Type.Filled;
            ring.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
            ring.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
            ring.fillClockwise = true;

            UnityEngine.UI.Text prompt = UiText("Prompt", hud.transform, new Vector2(0f, -80f), new Vector2(700f, 44f), 28, Color.white);
            UnityEngine.UI.Text toast = UiText("Toast", hud.transform, new Vector2(0f, 200f), new Vector2(900f, 60f), 40, new Color(1f, 0.85f, 0.25f));

            InteractionHud view = hud.AddComponent<InteractionHud>();
            SetProperty(view, "canvas", p => p.objectReferenceValue = canvas);
            SetProperty(view, "promptText", p => p.objectReferenceValue = prompt);
            SetProperty(view, "progressRing", p => p.objectReferenceValue = ring);
            SetProperty(view, "toastText", p => p.objectReferenceValue = toast);
            BuildMatchHud(hud.transform);
            foreach (Transform t in hud.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = 5; // UI: drawn by whichever camera the HUD is assigned to (overlay when hands show)
        }

        private static UnityEngine.UI.Text UiText(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            UnityEngine.UI.Text text = go.AddComponent<UnityEngine.UI.Text>();
            text.font = _font;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = colour;
            text.raycastTarget = false;
            UnityEngine.UI.Outline outline = go.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        private static UnityEngine.UI.Image UiImage(string name, Transform parent, Sprite sprite, Vector2 position, Vector2 size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            UnityEngine.UI.Image image = go.AddComponent<UnityEngine.UI.Image>();
            image.sprite = sprite;
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        // ------------------------------------------------------------------ helpers

        private static void AssignSpawnablePrefabs(NetworkManager networkManager)
        {
            string[] guids = AssetDatabase.FindAssets("t:DefaultPrefabObjects");
            if (guids.Length == 0)
            {
                Debug.LogError("[Setup] FishNet DefaultPrefabObjects asset not found. Run Tools → Fish-Networking → Utility → " +
                               "Refresh Default Prefabs, then assign it to NetworkManager → Spawnable Prefabs.");
                return;
            }
            if (guids.Length > 1)
                Debug.LogWarning($"[Setup] Found {guids.Length} DefaultPrefabObjects assets; using the first.");

            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            networkManager.SpawnablePrefabs = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(path);
            EditorUtility.SetDirty(networkManager);
        }

        private static Transform Room(Transform parent, string name)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        /// <summary>A 3 m high wall running along the X axis at the given Z.</summary>
        private static void WallAlongX(Transform parent, float z, float x0, float x1)
        {
            float length = Mathf.Abs(x1 - x0);
            Box($"Wall_X{z}_{x0}", parent, new Vector3((x0 + x1) * 0.5f, 1.5f, z), new Vector3(length, 3f, 0.3f), "Wall");
        }

        /// <summary>A 3 m high wall running along the Z axis at the given X.</summary>
        private static void WallAlongZ(Transform parent, float x, float z0, float z1)
        {
            float length = Mathf.Abs(z1 - z0);
            Box($"Wall_Z{x}_{z0}", parent, new Vector3(x, 1.5f, (z0 + z1) * 0.5f), new Vector3(0.3f, 3f, length), "Wall");
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 scale, string material, bool keepCollider = true)
        {
            GameObject go = Primitive(PrimitiveType.Cube, name, parent, position, scale, material, keepCollider);
            go.isStatic = true;
            return go;
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 scale, string material, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            if (!keepCollider)
                Object.DestroyImmediate(go.GetComponent<Collider>());
            if (Materials.TryGetValue(material, out Material mat))
                go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void Sign(Transform parent, string text, Vector3 position)
        {
            // Two-sided: one label facing each way through the doorway, with a board between them.
            // TextMesh's shader draws both faces, so without the board each label shows through mirrored.
            TextMesh front = CreateText($"Sign_{text}", parent, position + new Vector3(0f, 0f, -0.1f), text, 0.06f, new Color(0.15f, 0.15f, 0.2f));
            TextMesh back = CreateText($"Sign_{text}_Back", parent, position + new Vector3(0f, 0f, 0.1f), text, 0.06f, new Color(0.15f, 0.15f, 0.2f));
            back.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            float width = front.GetComponent<MeshRenderer>().bounds.size.x;
            if (width < 0.1f)
                width = text.Length * 0.3f; // fallback if the text mesh hasn't been generated yet
            Box($"SignBoard_{text}", parent, position, new Vector3(width + 0.4f, 0.6f, 0.1f), "Wall", keepCollider: false);
        }

        private static TextMesh CreateText(string name, Transform parent, Vector3 localPosition, string text, float characterSize, Color colour)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.characterSize = characterSize;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = colour;
            if (_font != null)
            {
                tm.font = _font;
                go.GetComponent<MeshRenderer>().sharedMaterial = _fontMaterial;
            }
            return tm;
        }

        private static void SetProperty(Object target, string propertyName, System.Action<SerializedProperty> set)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                Debug.LogError($"[Setup] {target.GetType().Name} has no serialized field '{propertyName}'. " +
                               "The library version may have changed — set it by hand in the inspector.");
                return;
            }
            set(prop);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string propertyName, params Object[] values)
        {
            SetProperty(target, propertyName, prop =>
            {
                prop.arraySize = values.Length;
                for (int i = 0; i < values.Length; i++)
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            });
        }
    }
}
