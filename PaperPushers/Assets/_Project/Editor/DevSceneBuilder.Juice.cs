using PaperPushers.Audio;
using PaperPushers.Player;
using PaperPushers.UI;
using UnityEditor;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// P7.3 juice: confetti and stink-cloud particles, footsteps + camera shake + a readable name-tag plate on the Player,
    /// and the scene's GameFeedback (sounds for noises, tasks, the Boss, catches, the shift bell and the results).
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private static GameObject _confettiPrefab;

        private static Material ParticleMaterial(string name, Color colour)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Shader shader = Shader.Find("Sprites/Default");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.color = colour;
            mat.mainTexture = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd").texture;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>A burst of coloured paper squares (results screen).</summary>
        private static void BuildConfettiPrefab()
        {
            var go = new GameObject("Confetti");
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 3.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.gravityModifier = 0.6f;
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(0.95f, 0.3f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.2f), 0.25f),
                        new GradientColorKey(new Color(0.3f, 0.8f, 0.4f), 0.5f), new GradientColorKey(new Color(0.3f, 0.55f, 0.95f), 0.75f),
                        new GradientColorKey(new Color(0.85f, 0.4f, 0.9f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            var colours = new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };
            main.startColor = colours;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 180) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.3f;
            ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            Material mat = ParticleMaterial("Confetti", Color.white);
            mat.mainTexture = null; // paper squares
            r.sharedMaterial = mat;
            _confettiPrefab = PrefabUtility.SaveAsPrefabAsset(go, $"{EffectPrefabsDir}/Confetti.prefab");
            Object.DestroyImmediate(go);
        }

        /// <summary>Green puffs drifting up out of the stink cloud.</summary>
        private static void AddStinkParticles(GameObject stink)
        {
            var go = new GameObject("StinkPuffs");
            go.transform.SetParent(stink.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = 3f;
            main.startSpeed = 0.25f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.gravityModifier = -0.05f;
            main.startColor = new Color(0.45f, 0.8f, 0.2f, 0.45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 5f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1f;
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMaterial("StinkPuff", Color.white);
        }

        /// <summary>Footsteps, camera shake and a readable name tag.</summary>
        private static void AddJuice(GameObject player, CharacterRigBuilder.Result human, Camera cam, TextMesh nameTag)
        {
            Footsteps steps = player.AddComponent<Footsteps>();
            SetProperty(steps, "body", p => p.objectReferenceValue = human.Animator);
            cam.gameObject.AddComponent<CameraShake>();

            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.name = "Plate";
            plate.transform.SetParent(nameTag.transform, false);
            var r = plate.GetComponent<Renderer>();
            r.sharedMaterial = ParticleMaterial("NameTagPlate", new Color(0.05f, 0.06f, 0.09f, 0.6f));
            r.sharedMaterial.mainTexture = null;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            NameTagPlate view = nameTag.gameObject.AddComponent<NameTagPlate>();
            SetProperty(view, "text", p => p.objectReferenceValue = nameTag);
            SetProperty(view, "plate", p => p.objectReferenceValue = plate.transform);
        }

        private static void BuildFeedback()
        {
            var go = new GameObject("Feedback");
            GameFeedback feedback = go.AddComponent<GameFeedback>();
            SetProperty(feedback, "confettiPrefab", p => p.objectReferenceValue = _confettiPrefab);
        }
    }
}
