using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Dumps what the vendored Quaternius FBX files contain (clips, humanoid mapping, meshes, sizes) to
    /// UnityLogs/character-assets.txt. Diagnostic only:
    /// Unity.exe -batchmode -nographics -projectPath PaperPushers -executeMethod PaperPushers.EditorTools.CharacterAssetReport.Run -quit
    /// </summary>
    public static class CharacterAssetReport
    {
        public static void Run()
        {
            var sb = new StringBuilder();
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/ThirdParty/Quaternius" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                sb.AppendLine($"=== {path}  type={importer.animationType}");
                Object[] all = AssetDatabase.LoadAllAssetsAtPath(path);

                Avatar avatar = all.OfType<Avatar>().FirstOrDefault();
                if (avatar != null)
                    sb.AppendLine($"  avatar valid={avatar.isValid} human={avatar.isHuman}");

                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null)
                {
                    foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        Mesh m = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                        sb.AppendLine($"  renderer {r.name} ({r.GetType().Name}) mesh={m?.name} verts={m?.vertexCount} submeshes={m?.subMeshCount} bounds={r.bounds.size}");
                        if (r is SkinnedMeshRenderer s)
                            sb.AppendLine($"    bones({s.bones.Length}): {string.Join(", ", s.bones.Take(80).Select(b => b.name))}");
                    }
                    if (avatar != null && avatar.isHuman)
                    {
                        HumanDescription hd = importer.humanDescription;
                        sb.AppendLine("  human map: " + string.Join(", ", hd.human.Take(25).Select(h => $"{h.humanName}={h.boneName}")));
                    }
                }

                foreach (AnimationClip clip in all.OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")))
                    sb.AppendLine($"  clip '{clip.name}' {clip.length:F2}s loop={clip.isLooping} human={clip.isHumanMotion}");
            }

            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "UnityLogs", "character-assets.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log($"[Characters] Report written to {outPath}");
        }
    }
}
