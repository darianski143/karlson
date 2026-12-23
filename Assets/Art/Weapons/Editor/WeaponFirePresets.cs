using Jimmy.Combat;
using UnityEditor;
using UnityEngine;

namespace Jimmy.Weapons.Editor
{
    // Default fire animation of each weapon. Assets are created once and then belong to the designer:
    // only "Reset Fire Animations To Presets" overwrites them.
    public static class WeaponFirePresets
    {
        public const string Folder = WeaponVisualSpecs.Settings;
        private const string Materials = "Assets/Art/Weapons/Materials";

        [MenuItem("Jimmy/Weapons/Build Fire Animations (missing)", false, 5)]
        public static void BuildMissing() { EnsureAll(false); AssetDatabase.SaveAssets(); }

        [MenuItem("Jimmy/Weapons/Reset Fire Animations To Presets", false, 6)]
        public static void ResetAll()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Reset fire animations",
                "Overwrite the fire animation assets of all weapons with the presets? Your tuning is lost.", "Reset", "Cancel")) return;
            EnsureAll(true); AssetDatabase.SaveAssets();
        }

        public static void EnsureAll(bool overwrite)
        {
            Ensure("Pistol", overwrite, Pistol);
            Ensure("Rifle", overwrite, Rifle);
            Ensure("Shotgun", overwrite, Shotgun);
            Ensure("Grenade launcher", overwrite, GrenadeLauncher);
        }

        private static void Ensure(string weapon, bool overwrite, System.Action<WeaponFireAnimation> preset)
        {
            var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{Folder}/{weapon}.asset");
            if (definition == null) return;
            string path = $"{Folder}/{weapon} fire.asset";
            var animation = AssetDatabase.LoadAssetAtPath<WeaponFireAnimation>(path);
            bool created = animation == null;
            if (created) animation = ScriptableObject.CreateInstance<WeaponFireAnimation>();
            if (created || overwrite) preset(animation);
            if (created) AssetDatabase.CreateAsset(animation, path);
            EditorUtility.SetDirty(animation);
            if (definition.fireAnimation == null) { definition.fireAnimation = animation; EditorUtility.SetDirty(definition); }
        }

        // ---------- presets ----------

        // Snappy: sharp muzzle flip, slide cycles, locks back on the last round.
        public static void Pistol(WeaponFireAnimation a)
        {
            a.intensity = 1f; a.springRecoil = 0.35f; a.flashSize = 1f; a.smoke = 1f; a.clicks = new float[0];
            a.body = new[]
            {
                Body("Snap", new Vector3(0f, 0.012f, -0.045f), new Vector3(-14f, 0f, 0f), false, 0, 0, 0.03f, 1, 0.09f, 0.35f, 0.19f, -0.06f, 0.27f, 0),
                Body("Twist", Vector3.zero, new Vector3(0f, 1.5f, 3f), true, 0, 0, 0.035f, 1, 0.2f, 0),
            };
            a.parts = new[] { Part("Slide", new Vector3(0f, 0f, -0.045f), true, new[] { WeaponActionParts.Slide }, 0, 0, 0.025f, 1, 0.055f, 1, 0.11f, 0) };
            Casing(a, 0.03f, new Vector2(0.012f, 0.024f), new Vector3(1.6f, 1.5f, -0.3f), Brass());
        }

        // Fast and mechanical: barrel and bolt hammer back and forth, small alternating shudder, no big flip.
        public static void Rifle(WeaponFireAnimation a)
        {
            a.intensity = 1f; a.springRecoil = 1f; a.flashSize = 0.85f; a.smoke = 0.5f; a.clicks = new float[0];
            a.body = new[]
            {
                Body("Chug", new Vector3(0f, 0.002f, -0.028f), new Vector3(-2.2f, 0f, 0f), false, 0, 0, 0.022f, 1, 0.07f, 0.15f, 0.1f, 0),
                Body("Shudder", new Vector3(0.002f, 0f, 0f), new Vector3(0f, 0.7f, 1.4f), true, 0, 0, 0.02f, 1, 0.06f, -0.4f, 0.1f, 0),
            };
            a.parts = new[]
            {
                Part("Barrel", new Vector3(0f, 0f, -0.035f), false, new[] { "Muzzle cap", "Front sight", "Barrel silhouette", "Barrel vent", "Upper barrel", "Blue barrel collar" },
                    0, 0, 0.018f, 1, 0.075f, 0),
                Part("Bolt", new Vector3(0f, 0f, -0.03f), false, new[] { "Top rear rail" }, 0, 0, 0.025f, 1, 0.08f, 0),
                Part("Magazine rattle", new Vector3(0f, -0.004f, 0f), false, new[] { "Curved magazine", "Magazine blue window", "Magazine window divider" }, 0, 0, 0.03f, 1, 0.09f, 0),
                Part("Trigger", new Vector3(0f, 0f, -0.008f), false, new[] { "Decorative trigger" }, 0, 0, 0.015f, 1, 0.08f, 0),
            };
            Casing(a, 0.02f, new Vector2(0.011f, 0.034f), new Vector3(2.4f, 1.3f, 0.3f), Brass());
        }

        // Two beats: a heavy blast, then the gun tilts and the pump is racked back and forward.
        public static void Shotgun(WeaponFireAnimation a)
        {
            a.intensity = 1f; a.springRecoil = 0.25f; a.flashSize = 1.8f; a.smoke = 2.5f; a.clicks = new[] { 0.34f, 0.5f };
            a.body = new[]
            {
                Body("Blast", new Vector3(0f, 0.02f, -0.1f), new Vector3(-16f, 0f, 2f), false, 0, 0, 0.035f, 1, 0.12f, 0.55f, 0.26f, 0),
                Body("Rack tilt", new Vector3(-0.03f, 0.035f, -0.02f), new Vector3(-4f, 0f, -18f), false, 0, 0, 0.2f, 0, 0.34f, 1, 0.46f, 0.9f, 0.62f, 0),
                Body("Rack shove", new Vector3(0f, -0.004f, 0.025f), new Vector3(2.5f, 0f, 0f), false, 0, 0, 0.42f, 0, 0.5f, 1, 0.62f, 0),
            };
            a.parts = new[] { Part("Pump", new Vector3(0f, 0f, -0.09f), false, new[] { WeaponActionParts.Pump }, 0, 0, 0.26f, 0, 0.35f, 1, 0.42f, 1, 0.51f, 0) };
            Casing(a, 0.34f, new Vector2(0.02f, 0.055f), new Vector3(1.5f, 1.3f, -0.2f), Shell());
        }

        // Slow heave: big push back, long recovery with a slight overshoot.
        public static void GrenadeLauncher(WeaponFireAnimation a)
        {
            a.intensity = 1f; a.springRecoil = 0.3f; a.flashSize = 0.7f; a.smoke = 3f; a.clicks = new float[0]; a.ejectCasing = false;
            a.body = new[]
            {
                Body("Thump", new Vector3(0f, 0.03f, -0.13f), new Vector3(-20f, 0f, 0f), false, 0, 0, 0.05f, 1, 0.2f, 0.45f, 0.42f, -0.08f, 0.55f, 0),
                Body("Roll", Vector3.zero, new Vector3(0f, 0f, 6f), true, 0, 0, 0.08f, 1, 0.3f, -0.3f, 0.5f, 0),
            };
            a.parts = new WeaponFireAnimation.PartTrack[0];
        }

        // ---------- helpers ----------

        private static WeaponFireAnimation.BodyTrack Body(string name, Vector3 position, Vector3 rotation, bool alternate, params float[] timeValue) =>
            new WeaponFireAnimation.BodyTrack { name = name, position = position, rotation = rotation, alternate = alternate, curve = Curve(timeValue) };

        private static WeaponFireAnimation.PartTrack Part(string name, Vector3 travel, bool hold, string[] parts, params float[] timeValue) =>
            new WeaponFireAnimation.PartTrack { name = name, travel = travel, holdWhenEmpty = hold, parts = parts, curve = Curve(timeValue) };

        private static AnimationCurve Curve(float[] timeValue)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i < timeValue.Length; i += 2) curve.AddKey(timeValue[i], timeValue[i + 1]);
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);   // no overshoot
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }
            return curve;
        }

        private static void Casing(WeaponFireAnimation a, float time, Vector2 size, Vector3 velocity, Material material)
        {
            a.ejectCasing = true; a.ejectTime = time; a.casingSize = size; a.ejectVelocity = velocity; a.casingMaterial = material;
        }

        private static Material Brass() => CasingMaterial("Mat_Casing_Brass", new Color(0.85f, 0.6f, 0.2f), 0.9f);
        private static Material Shell() => CasingMaterial("Mat_Casing_Shell", new Color(0.8f, 0.12f, 0.08f), 0f);

        private static Material CasingMaterial(string name, Color color, float metallic)
        {
            string path = $"{Materials}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Jimmy.Facility.Editor.FacilityPaths.EnsureFolder(Materials);
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Metallic", metallic); material.SetFloat("_Smoothness", 0.6f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
