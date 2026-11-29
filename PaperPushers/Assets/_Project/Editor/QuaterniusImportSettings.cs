using System.Collections.Generic;
using PaperPushers.Player;
using UnityEditor;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Import settings for the vendored Quaternius characters/animations (Assets/ThirdParty/Quaternius):
    /// • Humanoid rigs, so any animation retargets onto any character; no imported materials (we make our own).
    /// • Animation clips: "Armature|" prefix dropped, *_Loop clips loop, root motion baked into the pose
    ///   (movement comes from our CharacterController, not the animation).
    /// • Body meshes get outfit regions in their vertex colours (see <see cref="OutfitRegions"/>).
    /// </summary>
    public class QuaterniusImportSettings : AssetPostprocessor
    {
        private const string Root = "Assets/ThirdParty/Quaternius/";

        // Bump to force a reimport when these rules change.
        public override uint GetVersion() => 4;

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root))
                return;
            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            bool isBody = assetPath.StartsWith(Root + "Characters/");
            bool isAnimations = assetPath.StartsWith(Root + "Animations/");
            if (isBody || isAnimations)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = isAnimations;
                importer.isReadable = isBody; // vertex colours are written after import
            }
            else
            {
                // Hair/eyebrows: static meshes we parent to the head bone ourselves.
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
            }
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root) || !assetPath.Contains("_Normal"))
                return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.NormalMap;
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Root + "Animations/"))
                return;
            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation c in clips)
            {
                c.name = c.name.Replace("Armature|", "");
                bool loop = c.name.EndsWith("_Loop") || c.name == "Sword_Idle";
                c.loopTime = loop;
                c.loopPose = loop;
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;   // lying down (Death01) keeps its height
                c.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Root + "Characters/"))
                return;
            foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = smr.sharedMesh;
                if (mesh == null || mesh.name.StartsWith("Eye")) // eyes & eyebrows keep their own materials
                    continue;
                WriteOutfitRegions(mesh, smr.bones);
            }
        }

        private static void WriteOutfitRegions(Mesh mesh, Transform[] bones)
        {
            BoneWeight[] weights = mesh.boneWeights;
            var colours = new Color32[mesh.vertexCount];
            var totals = new Dictionary<OutfitRegion, float>(4);
            for (int i = 0; i < colours.Length; i++)
            {
                totals.Clear();
                BoneWeight w = weights[i];
                Add(totals, bones, w.boneIndex0, w.weight0);
                Add(totals, bones, w.boneIndex1, w.weight1);
                Add(totals, bones, w.boneIndex2, w.weight2);
                Add(totals, bones, w.boneIndex3, w.weight3);

                OutfitRegion best = OutfitRegion.Skin;
                float bestWeight = -1f;
                foreach (KeyValuePair<OutfitRegion, float> kv in totals)
                {
                    if (kv.Value > bestWeight)
                    {
                        best = kv.Key;
                        bestWeight = kv.Value;
                    }
                }
                colours[i] = best switch
                {
                    OutfitRegion.Shirt => new Color32(255, 0, 0, 255),
                    OutfitRegion.Trousers => new Color32(0, 255, 0, 255),
                    OutfitRegion.Shoes => new Color32(0, 0, 255, 255),
                    _ => new Color32(0, 0, 0, 255),
                };
            }
            mesh.colors32 = colours;
        }

        private static void Add(Dictionary<OutfitRegion, float> totals, Transform[] bones, int index, float weight)
        {
            if (weight <= 0f || index < 0 || index >= bones.Length || bones[index] == null)
                return;
            OutfitRegion r = OutfitRegions.ForBone(bones[index].name);
            totals[r] = (totals.TryGetValue(r, out float t) ? t : 0f) + weight;
        }
    }
}
