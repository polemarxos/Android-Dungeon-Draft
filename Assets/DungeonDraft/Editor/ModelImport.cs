using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DungeonDraft.EditorTools
{
    /// <summary>
    /// Import rules for the KayKit (Resources/KK) and Quaternius (Resources/QM) models:
    /// legacy animation with only the clips the game plays (keeps the APK small), no imported materials
    /// (the game assigns its own), and readable meshes for the dungeon pieces so a room can be merged into one mesh.
    /// </summary>
    public class ModelImport : AssetPostprocessor
    {
        const int Version = 5; // bump to force a re-import when these rules change

        static readonly HashSet<string> Keep = new HashSet<string>
        {
            // KayKit adventurers and skeletons
            "Idle", "Idle_Combat", "Walking_A", "Walking_D_Skeletons", "Running_A",
            "1H_Melee_Attack_Chop", "2H_Melee_Attack_Chop", "Dualwield_Melee_Attack_Slice", "Spellcast_Shoot",
            "Hit_A", "Death_A", "Death_C_Skeletons", "Cheer", "Spawn_Ground_Skeletons", "Taunt",
            // more combat variety
            "1H_Melee_Attack_Slice_Diagonal", "1H_Melee_Attack_Slice_Horizontal", "1H_Melee_Attack_Stab",
            "2H_Melee_Attack_Slice", "2H_Melee_Attack_Stab", "2H_Melee_Attack_Spin",
            "Dualwield_Melee_Attack_Chop", "Dualwield_Melee_Attack_Stab", "Spellcast_Long", "Spellcast_Raise",
            "Hit_B", "Death_B", "Block_Hit", "Dodge_Backward", "Dodge_Forward", "Jump_Full_Short",
            // room interactions and personality
            "Interact", "PickUp", "Use_Item", "Sit_Floor_Down", "Sit_Floor_Idle", "Sit_Floor_StandUp",
            "Walking_B", "Walking_C", "Idle_B", "No", "Jump",
            "Block", "Blocking", "Spellcasting",
            // Quaternius monsters
            "Walk", "Run", "Punch", "Weapon", "HitReact", "Death", "Yes", "Wave",
            "Bite_Front", "HitRecieve", "Dance", "Flying_Idle", "Fast_Flying", "Headbutt",
        };

        static bool Ours(string path) => path.Contains("/Resources/KK/") || path.Contains("/Resources/QM/");
        static bool Animated(string path) => path.Contains("/KK/Chars/") || (path.Contains("/Resources/QM/") && !path.Contains("/Tex/"));

        public override uint GetVersion() => Version;

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.isReadable = assetPath.Contains("/KK/Dungeon/");
            mi.meshCompression = ModelImporterMeshCompression.Medium;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            if (Animated(assetPath))
            {
                mi.animationType = ModelImporterAnimationType.Legacy;
                mi.importAnimation = true;
                mi.animationCompression = ModelImporterAnimationCompression.KeyframeReductionAndCompression;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!Ours(assetPath) || !Animated(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var src = mi.defaultClipAnimations;
            var keep = new List<ModelImporterClipAnimation>();
            var seen = new HashSet<string>();
            foreach (var c in src)
            {
                string shortName = c.name;
                int bar = shortName.LastIndexOf('|');
                if (bar >= 0) shortName = shortName.Substring(bar + 1);
                if (!Keep.Contains(shortName) || !seen.Add(shortName)) continue;
                c.name = shortName;
                bool loop = shortName.StartsWith("Idle") || shortName.StartsWith("Walk") || shortName.StartsWith("Run")
                            || shortName == "Flying_Idle" || shortName == "Fast_Flying" || shortName == "Dance" || shortName == "Sit_Floor_Idle";
                c.loopTime = loop;
                c.wrapMode = loop ? WrapMode.Loop : (shortName.StartsWith("Death") ? WrapMode.ClampForever : WrapMode.Once);
                keep.Add(c);
            }
            if (keep.Count > 0) mi.clipAnimations = keep.ToArray();
        }

        void OnPreprocessTexture()
        {
            if (!Ours(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed; // tiny palette atlases: keep colours exact
            ti.isReadable = false;
        }
    }
}
