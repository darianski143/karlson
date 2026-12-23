using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jimmy.Combat.Editor
{
    // Creates the bullet effect materials and settings once, and links them to every CombatTuning.
    public static class BulletEffectsBuilder
    {
        public const string Folder = "Assets/CombatGym/Effects";
        public const string SettingsPath = "Assets/CombatGym/Settings/Bullet effects.asset";

        [MenuItem("Jimmy/Combat/Build Bullet Effects", false, 0)]
        public static void Build()
        {
            var settings = AssetDatabase.LoadAssetAtPath<BulletEffectsSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<BulletEffectsSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            // HDR brightness lives in the material: particle vertex colours cannot exceed 1.
            settings.streak = settings.streak != null ? settings.streak : Material("Mat_FX_Streak", "Tex_FX_Streak", 1f);
            settings.glow = settings.glow != null ? settings.glow : Material("Mat_FX_Glow", "Tex_FX_Glow", 2.6f);
            settings.flash = settings.flash != null ? settings.flash : Material("Mat_FX_MuzzleFlash", "Tex_FX_MuzzleFlash", 3.5f);
            settings.smoke = settings.smoke != null ? settings.smoke : Material("Mat_FX_Smoke", "Tex_FX_Smoke", 1f);
            settings.hole = settings.hole != null ? settings.hole : Material("Mat_FX_BulletHole", "Tex_FX_BulletHole", 1f);
            settings.fire = settings.fire != null ? settings.fire : Material("Mat_FX_Fire", "Tex_FX_Fire", 3.2f);
            settings.ring = settings.ring != null ? settings.ring : Material("Mat_FX_Ring", "Tex_FX_Ring", 1.6f);
            settings.scorch = settings.scorch != null ? settings.scorch : Material("Mat_FX_Scorch", "Tex_FX_Scorch", 1f);
            settings.debris = settings.debris != null ? settings.debris : Debris();
            EditorUtility.SetDirty(settings);
            foreach (var guid in AssetDatabase.FindAssets("t:CombatTuning"))
            {
                var tuning = AssetDatabase.LoadAssetAtPath<CombatTuning>(AssetDatabase.GUIDToAssetPath(guid));
                if (tuning == null || tuning.bulletEffects != null) continue;
                tuning.bulletEffects = settings; EditorUtility.SetDirty(tuning);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("BULLET_EFFECTS_READY", settings);
        }

        private static Material Debris()
        {
            const string path = Folder + "/Mat_FX_Debris.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.13f, 0.13f, 0.14f)); material.SetFloat("_Smoothness", 0.25f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Material Material(string name, string texture, float brightness)
        {
            string path = $"{Folder}/{name}.mat", texturePath = $"{Folder}/{texture}.png";
            if (AssetImporter.GetAtPath(texturePath) is TextureImporter importer &&
                (importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency))
            {
                importer.wrapMode = TextureWrapMode.Clamp; importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;
            if (created) material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetColor("_BaseColor", new Color(brightness, brightness, brightness, 1f));
            // Alpha blending with HDR colour (not additive): the levels are mostly white, where additive light disappears.
            material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", 0f); material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            if (created) AssetDatabase.CreateAsset(material, path); else EditorUtility.SetDirty(material);
            return material;
        }
    }
}
