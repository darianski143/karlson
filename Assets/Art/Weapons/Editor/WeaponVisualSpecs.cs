using System.Collections.Generic;
using Jimmy.Combat;
using Jimmy.Facility.Editor;
using UnityEngine;

namespace Jimmy.Weapons.Editor
{
    public sealed class WeaponVisualSpec
    {
        public string prefabName;
        public string definitionPath;
        public string[] modelPaths;          // first one present and importable is used
        public bool proceduralFallback;      // no model file present -> build ShotgunDesign instead
        public float length;                 // barrel-axis length after scaling (m)
        public string muzzleHint;            // child whose centre marks the muzzle end (optional)
        public bool muzzleFromGeometry;      // no measured muzzle yet: use the centre of the model's front face
        // Socket fallbacks, normalised to the fitted half-extents (x = right, y = up, z = forward).
        // Empties named MuzzlePoint / EjectPoint / GripPoint inside the model take precedence.
        public Vector3 muzzle, eject, grip;
        public Vector3 viewModelOffset;
        public Dictionary<string, FacilitySlot> materials = new Dictionary<string, FacilitySlot>();
        public System.Action<WeaponDefinition> initializeNewDefinition;   // only when the definition asset is created
    }

    // Socket values were measured from the .blend geometry (Blender 5.0.2 files, 2026-10-19):
    //   pistol.blend         one mesh "Pistol", barrel along -X, grip down at +X; trigger guard ~ (-0.6, 0, 1.0) Blender units.
    //   arma_stilizata.blend 62 meshes + 120 outline curves; "Muzzle cap" at -X, "Pistol grip" x 1.36..2.78, "Main receiver".
    public static class WeaponVisualSpecs
    {
        public const string ModelFolder = "Assets/Art/Models/Weapons";
        public const string PrefabFolder = "Assets/Art/Prefabs/Weapons";
        public const string MeshFolder = "Assets/Art/Weapons/Meshes";
        public const string Settings = "Assets/CombatGym/Settings";

        public static readonly WeaponVisualSpec Pistol = new WeaponVisualSpec
        {
            prefabName = "Weapon_Pistol",
            definitionPath = Settings + "/Pistol.asset",
            modelPaths = new[] { ModelFolder + "/pistol.blend", ModelFolder + "/pistol.fbx" },
            length = 0.34f,
            muzzle = new Vector3(0f, 0.643f, 1f),
            eject = new Vector3(1f, 0.8f, -0.114f),
            grip = new Vector3(0f, -0.142f, -0.455f),
            viewModelOffset = new Vector3(0f, 0.02f, -0.04f),
            materials = new Dictionary<string, FacilitySlot>
            {
                { "Material.003", FacilitySlot.Cyan },   // emission (0, 0.93, 1)
                { "Material.002", FacilitySlot.Dark },   // body grey 0.08
                { "Material.001", FacilitySlot.Dark },   // black lines
                { "Material", FacilitySlot.White },
            },
        };

        public static readonly WeaponVisualSpec Rifle = new WeaponVisualSpec
        {
            prefabName = "Weapon_Rifle",
            definitionPath = Settings + "/Rifle.asset",
            modelPaths = new[] { ModelFolder + "/arma_stilizata.blend", ModelFolder + "/arma_stilizata.fbx", ModelFolder + "/rifle.fbx" },
            length = 0.92f,
            muzzleHint = "Muzzle cap",
            muzzle = new Vector3(0f, 0.415f, 1f),
            eject = new Vector3(0.84f, 0.608f, -0.004f),
            grip = new Vector3(0f, 0.113f, -0.266f),
            viewModelOffset = new Vector3(0.01f, -0.03f, 0.12f),
            materials = new Dictionary<string, FacilitySlot>
            {
                { "Ceramic white", FacilitySlot.White },
                { "Electric blue", FacilitySlot.Cyan },
                { "Graphite", FacilitySlot.Dark },
                { "Outline", FacilitySlot.Dark },
            },
            initializeNewDefinition = d =>
            {
                d.displayName = "Rifle";
                d.kind = WeaponKind.Pistol;          // hitscan, one ray per shot
                d.automatic = true;
                d.damage = 22f;
                d.shotInterval = 0.11f;
                d.range = 120f;
                d.spreadDegrees = 0.8f;
                d.targetImpulse = 2f;
                d.playerRecoil = 0.12f;
                d.viewKick = 0.45f;
                d.magazineCapacity = 20;
                d.flipSpeed = 480f;                  // one heavy 360 degree flip in 0.75 s ...
                d.roundsPerFlip = 20;                // ... refills the whole magazine
            },
        };

        public static readonly WeaponVisualSpec Shotgun = new WeaponVisualSpec
        {
            prefabName = ShotgunDesign.Name,
            definitionPath = Settings + "/Shotgun.asset",
            // Drop shotgun.blend (or .fbx) here and run Build Weapon Visuals: the procedural placeholder is replaced.
            modelPaths = new[] { ModelFolder + "/shotgun.blend", ModelFolder + "/shotgun.fbx", ModelFolder + "/Shotgun.blend", ModelFolder + "/Shotgun.fbx" },
            proceduralFallback = true,
            length = ShotgunDesign.Length,
            muzzleFromGeometry = true,
            // Layout of the reference drawing (same proportions as ShotgunDesign); empties in the model win.
            eject = new Vector3(1f, 0.67f, -0.287f),
            grip = new Vector3(0f, 0.095f, -0.547f),
            viewModelOffset = new Vector3(0.01f, -0.02f, 0.08f),
        };

        public static IEnumerable<WeaponVisualSpec> All
        {
            get { yield return Pistol; yield return Rifle; yield return Shotgun; }
        }
    }
}
