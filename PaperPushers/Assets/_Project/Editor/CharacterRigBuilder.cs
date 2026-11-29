using System.Collections.Generic;
using System.Linq;
using PaperPushers.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Generates the human character pieces from the vendored Quaternius assets: the shared Animator
    /// controller (+ Boss override), materials, and a ready-to-use "HumanVisual" hierarchy (both bodies,
    /// hairstyles, tie) with <see cref="CharacterAppearance"/> + <see cref="CharacterAnimator"/>.
    /// Called by <see cref="DevSceneBuilder"/>; safe to re-run.
    /// </summary>
    public static class CharacterRigBuilder
    {
        private const string Q = "Assets/ThirdParty/Quaternius/";
        private const string AnimationDir = "Assets/_Project/Animation";
        private const string MaterialsDir = "Assets/_Project/Materials/Characters";
        public const string ControllerPath = AnimationDir + "/Human.controller";
        public const string BossOverridePath = AnimationDir + "/Boss.overrideController";

        /// <summary>Animator state names (also used by tests and the AutoPilot status line).</summary>
        public static readonly string[] StateNames =
            { "Locomotion", "Airborne", "Land", "Nap", "Working", "Kneeling", "Sitting", "Talking", "Interact", "Celebrate", "Point" };

        private static readonly Color[] HairColours =
        {
            new Color(0.28f, 0.18f, 0.11f), // brown
            new Color(0.10f, 0.08f, 0.07f), // black
            new Color(0.93f, 0.78f, 0.46f), // blonde
            new Color(0.62f, 0.28f, 0.14f), // auburn
        };

        public class Result
        {
            public GameObject Root;
            public CharacterAppearance Appearance;
            public CharacterAnimator Animator;
            public Renderer[] Renderers;
        }

        // ------------------------------------------------------------------ animator

        public static AnimatorController BuildController()
        {
            EnsureFolder(AnimationDir);
            if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null)
                AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            c.AddParameter("Speed", AnimatorControllerParameterType.Float);
            c.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            c.AddParameter("Pose", AnimatorControllerParameterType.Int);
            c.AddParameter("Interact", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Celebrate", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Point", AnimatorControllerParameterType.Trigger);
            AnimatorControllerParameter[] ps = c.parameters;
            ps[1].defaultBool = true;
            c.parameters = ps;

            AnimatorStateMachine sm = c.layers[0].stateMachine;

            // Locomotion: blend by measured speed (walk 4 m/s ≈ jog clip, sprint 6.5 m/s).
            AnimatorState loco = c.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("Idle_Loop"), 0f);
            tree.AddChild(Clip("Walk_Loop"), 1.5f);
            tree.AddChild(Clip("Jog_Fwd_Loop"), 3.8f);
            tree.AddChild(Clip("Sprint_Loop"), 6.5f);
            sm.defaultState = loco;
            loco.writeDefaultValues = true;

            AnimatorState airborne = State(sm, "Airborne", "Jump_Loop", 1);
            AnimatorState land = State(sm, "Land", "Jump_Land", 2);
            AnimatorState interact = State(sm, "Interact", "Interact", 3);
            AnimatorState celebrate = State(sm, "Celebrate", "Dance_Loop", 4);
            AnimatorState point = State(sm, "Point", "Spell_Simple_Shoot", 5);

            // Jump / fall
            Cond(Transition(loco, airborne, 0.1f), AnimatorConditionMode.IfNot, 0, "Grounded");
            Cond(Transition(airborne, land, 0.05f), AnimatorConditionMode.If, 0, "Grounded");
            Transition(land, loco, 0.15f, exitTime: 0.3f);
            Cond(Transition(land, loco, 0.1f), AnimatorConditionMode.Greater, 0.5f, "Speed");

            // One-shots
            Cond(Transition(loco, interact, 0.1f), AnimatorConditionMode.If, 0, "Interact");
            Transition(interact, loco, 0.2f, exitTime: 0.8f);
            Cond(Transition(loco, celebrate, 0.15f), AnimatorConditionMode.If, 0, "Celebrate");
            Transition(celebrate, loco, 0.25f, exitTime: 1.6f);
            Cond(Transition(celebrate, loco, 0.15f), AnimatorConditionMode.Greater, 1f, "Speed");
            Cond(Transition(loco, point, 0.15f), AnimatorConditionMode.If, 0, "Point");
            Transition(point, loco, 0.2f, exitTime: 0.9f);

            // Whole-body poses (PoseType values), entered from anywhere, left when Pose returns to Normal.
            PoseState(sm, loco, "Nap", "Death01", PoseType.Sleeping, 6);
            PoseState(sm, loco, "Working", "Interact", PoseType.Working, 7);
            PoseState(sm, loco, "Kneeling", "Fixing_Kneeling", PoseType.Kneeling, 8);
            PoseState(sm, loco, "Sitting", "Sitting_Idle_Loop", PoseType.Sitting, 9);
            PoseState(sm, loco, "Talking", "Idle_Talking_Loop", PoseType.Talking, 10);
            PoseState(sm, loco, "LookingBusy", "Interact", PoseType.LookingBusy, 11); // fake-typing (P4.4)

            AddCarryLayer(c);

            EditorUtility.SetDirty(c);
            return c;
        }

        /// <summary>
        /// Layer 1 "Carry": arms only (avatar mask), holding the arms-forward pose from the driving clip, so
        /// carriers visibly hold the item while their legs keep walking. CharacterAnimator sets its weight.
        /// </summary>
        private static void AddCarryLayer(AnimatorController c)
        {
            const string maskPath = AnimationDir + "/ArmsOnly.mask";
            if (AssetDatabase.LoadAssetAtPath<Object>(maskPath) != null)
                AssetDatabase.DeleteAsset(maskPath);
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            AssetDatabase.CreateAsset(mask, maskPath);

            var sm = new AnimatorStateMachine { name = "Carry", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(sm, c);
            AnimatorState hold = sm.AddState("Carry", new Vector3(300f, 0f, 0f));
            hold.motion = Clip("Driving_Loop");
            hold.writeDefaultValues = true;
            sm.defaultState = hold;

            c.AddLayer(new AnimatorControllerLayer
            {
                name = "Carry",
                stateMachine = sm,
                avatarMask = mask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
            });
        }

        public static AnimatorOverrideController BuildBossOverride(AnimatorController controller)
        {
            var o = new AnimatorOverrideController(controller) { name = "Boss" };
            AnimationClip formal = Clip("Walk_Formal_Loop");
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>
            {
                new KeyValuePair<AnimationClip, AnimationClip>(Clip("Walk_Loop"), formal),
                new KeyValuePair<AnimationClip, AnimationClip>(Clip("Jog_Fwd_Loop"), formal),
            };
            o.ApplyOverrides(overrides);
            if (AssetDatabase.LoadAssetAtPath<Object>(BossOverridePath) != null)
                AssetDatabase.DeleteAsset(BossOverridePath);
            AssetDatabase.CreateAsset(o, BossOverridePath);
            return o;
        }

        private static AnimatorState State(AnimatorStateMachine sm, string name, string clip, int row)
        {
            AnimatorState s = sm.AddState(name, new Vector3(300f, row * 60f, 0f));
            s.motion = Clip(clip);
            s.writeDefaultValues = true;
            return s;
        }

        private static void PoseState(AnimatorStateMachine sm, AnimatorState loco, string name, string clip, PoseType pose, int row)
        {
            AnimatorState s = sm.AddState(name, new Vector3(600f, row * 60f, 0f));
            s.motion = Clip(clip);
            s.writeDefaultValues = true;
            AnimatorStateTransition enter = sm.AddAnyStateTransition(s);
            enter.canTransitionToSelf = false;
            enter.hasExitTime = false;
            enter.duration = 0.25f;
            enter.AddCondition(AnimatorConditionMode.Equals, (int)pose, "Pose");
            Cond(Transition(s, loco, 0.35f), AnimatorConditionMode.Equals, (int)PoseType.Normal, "Pose");
        }

        private static AnimatorStateTransition Transition(AnimatorState from, AnimatorState to, float duration, float exitTime = -1f)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = exitTime >= 0f;
            t.exitTime = Mathf.Max(0f, exitTime);
            t.hasFixedDuration = true;
            t.duration = duration;
            return t;
        }

        private static AnimatorStateTransition Cond(AnimatorStateTransition t, AnimatorConditionMode mode, float threshold, string parameter)
        {
            t.AddCondition(mode, threshold, parameter);
            return t;
        }

        private static AnimationClip Clip(string name)
        {
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(Q + "Animations/UAL1_Standard.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
            if (clip == null)
                Debug.LogError($"[Setup] Animation clip '{name}' not found in UAL1_Standard.fbx");
            return clip;
        }

        // ------------------------------------------------------------------ materials

        private static Material Mat(string name, Shader shader, System.Action<Material> setup)
        {
            EnsureFolder(MaterialsDir);
            string path = $"{MaterialsDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D Tex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Q + "Textures/" + file);

        // ------------------------------------------------------------------ visual

        /// <summary>
        /// Builds a "HumanVisual" under <paramref name="parent"/>: male + female bodies (one active at a time),
        /// hairstyles, a tie, materials and the Animator controller.
        /// </summary>
        public static Result BuildHumanVisual(Transform parent, RuntimeAnimatorController controller, bool boss)
        {
            Shader character = Shader.Find("PaperPushers/Character");
            Shader standard = Shader.Find("Standard");
            Material male = Mat("Body_Male", character, m =>
            {
                m.SetTexture("_MainTex", Tex("T_Superhero_Male_Light.png"));
                m.SetTexture("_BumpMap", Tex("T_Superhero_Male_Normal.png"));
            });
            Material female = Mat("Body_Female", character, m =>
            {
                m.SetTexture("_MainTex", Tex("T_Superhero_Female_Light_BaseColor.png"));
                m.SetTexture("_BumpMap", Tex("T_Superhero_Female_Normal.png"));
            });
            Material eyes = Mat("Eyes", standard, m => { m.mainTexture = Tex("T_Eye_Brown.png"); m.SetFloat("_Glossiness", 0.8f); });
            Material brows = Mat("Eyebrows", standard, m => { m.color = new Color(0.15f, 0.1f, 0.08f); m.SetFloat("_Glossiness", 0.1f); });
            Material[] hair = HairColours.Select((col, i) => Mat($"Hair_{i}", standard, m =>
            {
                m.mainTexture = Tex("T_Hair_1_BaseColor.png");
                m.color = col;
                m.SetFloat("_Glossiness", 0.25f);
            })).ToArray();
            Material greyHair = Mat("Hair_Grey", standard, m => { m.mainTexture = Tex("T_Hair_1_BaseColor.png"); m.color = new Color(0.62f, 0.62f, 0.64f); });
            Material tie = boss
                ? Mat("Tie_Red", standard, m => { m.color = new Color(0.75f, 0.08f, 0.08f); m.SetFloat("_Glossiness", 0.5f); })
                : Mat("Tie_Navy", standard, m => { m.color = new Color(0.12f, 0.15f, 0.30f); m.SetFloat("_Glossiness", 0.4f); });

            var root = new GameObject("HumanVisual");
            root.transform.SetParent(parent, false);

            var variants = new List<CharacterAppearance.BodyVariant>();
            var maleHair = boss
                ? new[] { ("Hair_SimpleParted", greyHair) }
                : new[] { ("Hair_SimpleParted", hair[0]), ("Hair_Buzzed", hair[1]), ("Hair_SimpleParted", hair[2]), ("Hair_Buzzed", hair[3]) };
            variants.Add(BuildBody(root.transform, "Superhero_Male_FullBody", male, eyes, brows, tie,
                Tex("T_Superhero_Male_Light.png"), Tex("T_Superhero_Male_Dark.png"), maleHair));
            if (!boss)
            {
                var femaleHair = new[] { ("Hair_Long", hair[3]), ("Hair_Buns", hair[1]), ("Hair_Long", hair[2]), ("Hair_BuzzedFemale", hair[0]) };
                variants.Add(BuildBody(root.transform, "Superhero_Female_FullBody", female, eyes, brows, tie,
                    Tex("T_Superhero_Female_Light_BaseColor.png"), Tex("T_Superhero_Female_Dark_BaseColor.png"), femaleHair));
            }

            foreach (Animator a in root.GetComponentsInChildren<Animator>(true))
            {
                a.runtimeAnimatorController = controller;
                a.applyRootMotion = false;
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            CharacterAppearance appearance = root.AddComponent<CharacterAppearance>();
            SerializedObject so = new SerializedObject(appearance);
            SerializedProperty list = so.FindProperty("bodies");
            list.arraySize = variants.Count;
            for (int i = 0; i < variants.Count; i++)
            {
                SerializedProperty e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("root").objectReferenceValue = variants[i].root;
                e.FindPropertyRelative("body").objectReferenceValue = variants[i].body;
                e.FindPropertyRelative("lightSkin").objectReferenceValue = variants[i].lightSkin;
                e.FindPropertyRelative("darkSkin").objectReferenceValue = variants[i].darkSkin;
                SerializedProperty hairs = e.FindPropertyRelative("hairstyles");
                hairs.arraySize = variants[i].hairstyles.Length;
                for (int h = 0; h < variants[i].hairstyles.Length; h++)
                    hairs.GetArrayElementAtIndex(h).objectReferenceValue = variants[i].hairstyles[h];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            // Show one body in the editor; runtime picks per player.
            for (int i = 0; i < variants.Count; i++)
                variants[i].root.SetActive(i == 0);

            CharacterAnimator animator = root.AddComponent<CharacterAnimator>();
            return new Result
            {
                Root = root,
                Appearance = appearance,
                Animator = animator,
                Renderers = root.GetComponentsInChildren<Renderer>(true),
            };
        }

        // ------------------------------------------------------------------ first-person viewmodel (P7.3b)

        public class ViewmodelResult
        {
            public GameObject Root;
            public Camera OverlayCamera;
            public GameObject[] Bodies;
            public Renderer[] Renderers;
            public Transform HandSocket;
        }

        /// <summary>Make sure the FirstPersonArms layer exists (user layer 8 or the first free one). Returns its index.</summary>
        public static int EnsureArmsLayer()
        {
            int existing = LayerMask.NameToLayer(FirstPersonView.ArmsLayerName);
            if (existing >= 0)
                return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty l = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(l.stringValue))
                {
                    l.stringValue = FirstPersonView.ArmsLayerName;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    return i;
                }
            }
            Debug.LogError("[Setup] No free layer for FirstPersonArms");
            return 0;
        }

        /// <summary>
        /// Arms-only copies of both bodies under the player camera, on the FirstPersonArms layer, plus the overlay
        /// camera that draws them (and the HUD) on top of the world. Order of bodies matches BuildHumanVisual.
        /// </summary>
        public static ViewmodelResult BuildViewmodel(Camera playerCamera, RuntimeAnimatorController controller, int armsLayer)
        {
            Shader character = Shader.Find("PaperPushers/Character");
            Material male = Mat("Body_Male_Arms", character, m =>
            {
                m.SetTexture("_MainTex", Tex("T_Superhero_Male_Light.png"));
                m.SetTexture("_BumpMap", Tex("T_Superhero_Male_Normal.png"));
                m.SetFloat("_ArmsOnly", 1f);
            });
            Material female = Mat("Body_Female_Arms", character, m =>
            {
                m.SetTexture("_MainTex", Tex("T_Superhero_Female_Light_BaseColor.png"));
                m.SetTexture("_BumpMap", Tex("T_Superhero_Female_Normal.png"));
                m.SetFloat("_ArmsOnly", 1f);
            });

            // The world camera doesn't draw the arms layer; the overlay camera draws only arms + UI.
            playerCamera.cullingMask &= ~(1 << armsLayer);
            var overlayGo = new GameObject("ViewmodelCamera");
            overlayGo.transform.SetParent(playerCamera.transform, false);
            Camera overlay = overlayGo.AddComponent<Camera>();
            overlay.clearFlags = CameraClearFlags.Depth;
            overlay.cullingMask = (1 << armsLayer) | (1 << 5); // FirstPersonArms + UI
            overlay.depth = playerCamera.depth + 1f;
            overlay.fieldOfView = 60f;
            overlay.nearClipPlane = 0.01f;
            overlay.farClipPlane = 10f;
            overlay.enabled = false;

            var root = new GameObject("Viewmodel");
            root.transform.SetParent(playerCamera.transform, false);
            var bodies = new List<GameObject>();
            var renderers = new List<Renderer>();
            foreach ((string model, Material mat) in new[] { ("Superhero_Male_FullBody", male), ("Superhero_Female_FullBody", female) })
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Q + "Characters/" + model + ".fbx");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
                go.name = model.Contains("Female") ? "Arms_Female" : "Arms_Male";
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // models face −Z

                Renderer bodyRenderer = null;
                foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool isBody = !r.name.StartsWith("Eyes") && !r.name.StartsWith("Eyebrows");
                    r.enabled = isBody;
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.updateWhenOffscreen = true;
                    if (isBody)
                        bodyRenderer = r;
                }

                // Shoulders just below and behind the eye, so the raised hands sit in the lower part of the view.
                Transform head = FindDeep(go.transform, "Head");
                if (head != null)
                {
                    Vector3 headInRoot = root.transform.InverseTransformPoint(head.position);
                    go.transform.localPosition = -headInRoot; // head at the viewmodel origin; FirstPersonView offsets the root
                }

                Animator a = go.GetComponent<Animator>();
                if (a != null)
                {
                    a.runtimeAnimatorController = controller;
                    a.applyRootMotion = false;
                    a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = armsLayer;
                go.SetActive(bodies.Count == 0);
                bodies.Add(go);
                renderers.Add(bodyRenderer);
            }

            var socket = new GameObject("ViewmodelHandSocket").transform;
            socket.SetParent(root.transform, false);
            socket.localPosition = new Vector3(0f, -0.3f, 0.5f);
            root.layer = armsLayer;
            root.SetActive(false);

            return new ViewmodelResult
            {
                Root = root,
                OverlayCamera = overlay,
                Bodies = bodies.ToArray(),
                Renderers = renderers.ToArray(),
                HandSocket = socket,
            };
        }

        private static CharacterAppearance.BodyVariant BuildBody(Transform parent, string model, Material body, Material eyes,
            Material brows, Material tieMaterial, Texture light, Texture dark, (string hair, Material mat)[] hairs)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Q + "Characters/" + model + ".fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = model.Contains("Female") ? "Body_Female" : "Body_Male";
            // The Quaternius models face −Z; turn them to face the player's forward (+Z).
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Vector3 facing = parent.forward;

            Renderer bodyRenderer = null;
            foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name.StartsWith("Eyes"))
                    r.sharedMaterial = eyes;
                else if (r.name.StartsWith("Eyebrows"))
                    r.sharedMaterial = brows;
                else
                {
                    r.sharedMaterial = body;
                    bodyRenderer = r;
                }
                r.updateWhenOffscreen = true;
            }

            Transform head = FindDeep(go.transform, "Head");
            var hairObjects = new List<GameObject>();
            foreach ((string hairModel, Material mat) in hairs)
            {
                var hairAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Q + "Hair/" + hairModel + ".fbx");
                var h = (GameObject)PrefabUtility.InstantiatePrefab(hairAsset, head);
                // The hair meshes are modelled relative to the character's origin (feet), not the head bone:
                // line them up with the model, but keep them parented to the head so they follow it.
                h.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
                Vector3 headScale = head.lossyScale;
                h.transform.localScale = new Vector3(1f / headScale.x, 1f / headScale.y, 1f / headScale.z);
                foreach (Renderer r in h.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterial = mat;
                hairObjects.Add(h);
            }

            AddTie(go, bodyRenderer as SkinnedMeshRenderer, tieMaterial, facing);

            return new CharacterAppearance.BodyVariant
            {
                root = go,
                body = bodyRenderer,
                lightSkin = light,
                darkSkin = dark,
                hairstyles = hairObjects.ToArray(),
            };
        }

        /// <summary>A simple tie (knot + blade) on the chest, parented to the upper spine so it moves with the body.</summary>
        private static void AddTie(GameObject character, SkinnedMeshRenderer body, Material material, Vector3 forward)
        {
            Transform chest = FindDeep(character.transform, "spine_03");
            Transform neck = FindDeep(character.transform, "neck_01");
            if (chest == null || neck == null || body == null)
                return;

            // Find the chest surface by raycasting the baked body mesh from the front.

            var baked = new Mesh();
            body.BakeMesh(baked, true);
            var probe = new GameObject("TieProbe");
            probe.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
            var collider = probe.AddComponent<MeshCollider>();
            collider.sharedMesh = baked;
            Physics.SyncTransforms();

            Vector3 knotTarget = Vector3.Lerp(neck.position, chest.position, 0.35f);
            float surface = 0.12f;
            if (collider.Raycast(new Ray(knotTarget + forward * 1f, -forward), out RaycastHit hit, 2f))
                surface = Vector3.Dot(hit.point - knotTarget, forward);
            Object.DestroyImmediate(probe);
            Object.DestroyImmediate(baked);

            var tie = new GameObject("Tie");
            tie.transform.SetParent(chest, true);
            tie.transform.position = knotTarget + forward * (surface + 0.035f);
            tie.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            Vector3 boneScale = chest.lossyScale; // FBX bones may carry a scale; keep the tie in metres
            tie.transform.localScale = new Vector3(1f / boneScale.x, 1f / boneScale.y, 1f / boneScale.z);
            TiePart(tie.transform, "Knot", new Vector3(0f, 0f, 0f), new Vector3(0.07f, 0.065f, 0.045f), material);
            TiePart(tie.transform, "Blade", new Vector3(0f, -0.18f, 0.005f), new Vector3(0.085f, 0.31f, 0.025f), material);
        }

        private static void TiePart(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, float tiltX = 0f)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(tiltX, 0f, 0f);
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                    return t;
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
