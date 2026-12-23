using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Jimmy.Facility.Editor
{
    public static class FacilityPaths
    {
        public const string Root = "Assets/Art/Facility";
        public const string Materials = Root + "/Materials";
        public const string Textures = Root + "/Textures";
        public const string Meshes = Root + "/Meshes";
        public const string Prefabs = Root + "/Prefabs/Environment";
        public const string Scenes = Root + "/Scenes";
        public const string Settings = Root + "/Settings";
        public const string ShowcaseScene = Scenes + "/FacilityShowcase.unity";

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        public static string Absolute(string assetPath) =>
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);
    }

    // URP/Lit palette. Index = (int)FacilitySlot.
    public static class FacilityPalette
    {
        public static readonly string[] Names =
        {
            "Mat_Facility_WallWhite",   // White
            "Mat_Facility_FloorGrid",   // Floor
            "Mat_Facility_AccentDark",  // Dark
            "Mat_Emissive_Cyan",        // Cyan
            "Mat_Emissive_Orange",      // Orange
            "Mat_Facility_Glass",       // Glass
            "Mat_Emissive_Red",         // Red    (door locked)
            "Mat_Emissive_Green",       // Green  (door open)
        };

        public static readonly Color Cyan = new Color(0.1f, 0.85f, 1f);
        public static readonly Color Orange = new Color(1f, 0.42f, 0.05f);
        public static readonly Color Red = new Color(1f, 0.08f, 0.05f);
        public static readonly Color Green = new Color(0.15f, 1f, 0.35f);
        public const float EmissionIntensity = 4f;

        public static Material[] Ensure(bool rebuild)
        {
            FacilityPaths.EnsureFolder(FacilityPaths.Materials);
            var wallTexture = FacilityTextures.Ensure("Tex_Facility_WallPanel", rebuild, FacilityTextures.WallPanel);
            var floorTexture = FacilityTextures.Ensure("Tex_Facility_FloorGrid", rebuild, FacilityTextures.FloorGrid);
            var materials = new Material[FacilityMeshBuilder.SlotCount];
            materials[(int)FacilitySlot.White] = Lit(Names[0], rebuild, m => Opaque(m, Color.white, 0.65f, 0f, wallTexture));
            materials[(int)FacilitySlot.Floor] = Lit(Names[1], rebuild, m => Opaque(m, Color.white, 0.45f, 0f, floorTexture));
            materials[(int)FacilitySlot.Dark] = Lit(Names[2], rebuild, m => Opaque(m, new Color(0.11f, 0.12f, 0.14f), 0.4f, 0.35f, null));
            materials[(int)FacilitySlot.Cyan] = Lit(Names[3], rebuild, m => Emissive(m, new Color(0.04f, 0.22f, 0.27f), Cyan));
            materials[(int)FacilitySlot.Orange] = Lit(Names[4], rebuild, m => Emissive(m, new Color(0.3f, 0.1f, 0.02f), Orange));
            materials[(int)FacilitySlot.Glass] = Lit(Names[5], rebuild, Glass);
            materials[(int)FacilitySlot.Red] = Lit(Names[6], rebuild, m => Emissive(m, new Color(0.3f, 0.03f, 0.02f), Red));
            materials[(int)FacilitySlot.Green] = Lit(Names[7], rebuild, m => Emissive(m, new Color(0.04f, 0.3f, 0.1f), Green));
            return materials;
        }

        // Existing materials are kept unless rebuilding; a rebuild rewrites them in place (GUIDs preserved).
        private static Material Lit(string name, bool rebuild, System.Action<Material> setup)
        {
            string path = $"{FacilityPaths.Materials}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null && !rebuild) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new System.InvalidOperationException("URP Lit shader missing.");
            bool created = material == null;
            if (created) material = new Material(shader) { name = name };
            else material.shader = shader;
            setup(material);
            if (created) AssetDatabase.CreateAsset(material, path);
            else EditorUtility.SetDirty(material);
            return material;
        }

        private static void Opaque(Material m, Color color, float smoothness, float metallic, Texture2D baseMap)
        {
            m.SetFloat("_WorkflowMode", 1f);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.SetFloat("_ZWrite", 1f);
            m.SetOverrideTag("RenderType", "Opaque");
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Geometry;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_EnvironmentReflections", 1f);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetTexture("_BaseMap", baseMap);
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        private static void Emissive(Material m, Color baseColor, Color emission)
        {
            Opaque(m, baseColor, 0.5f, 0f, null);
            m.SetColor("_EmissionColor", emission * EmissionIntensity);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }

        private static void Glass(Material m)
        {
            Opaque(m, new Color(0.6f, 0.85f, 0.95f, 0.2f), 0.95f, 0f, null);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
        }
    }

    // Procedural, tileable 512 px textures (1 tile = 4 m -> 128 px per metre).
    public static class FacilityTextures
    {
        public const int Size = 512;

        public static Texture2D Ensure(string name, bool rebuild, System.Func<int, int, Color32> pixel)
        {
            FacilityPaths.EnsureFolder(FacilityPaths.Textures);
            string path = $"{FacilityPaths.Textures}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null && !rebuild) return existing;

            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    pixels[y * Size + x] = pixel(x, y);
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(FacilityPaths.Absolute(path), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Light grey floor panels: strong seam every 2 m, faint seam every 1 m, soft bevel highlight.
        public static Color32 FloorGrid(int x, int y)
        {
            int major = Mathf.Min(Seam(x, 256), Seam(y, 256));
            int minor = Mathf.Min(Seam(x, 128), Seam(y, 128));
            float v = major < 2 ? 0.56f : major < 4 ? 0.9f : minor < 1 ? 0.74f : 0.83f;
            return Grey(v + Noise(x, y) * 0.012f, 0.008f, 0.02f);
        }

        // Clean white wall: subtle 2 m x 2 m panel seams.
        public static Color32 WallPanel(int x, int y)
        {
            int seam = Mathf.Min(Seam(x, 256), Seam(y, 256));
            float v = seam < 2 ? 0.82f : seam < 3 ? 0.97f : 0.95f;
            return Grey(v + Noise(x, y) * 0.006f, 0.004f, 0.012f);
        }

        // Pixel distance to the nearest seam line; wraps so the texture tiles seamlessly.
        private static int Seam(int p, int period)
        {
            int m = p % period;
            return Mathf.Min(m, period - m);
        }

        private static Color32 Grey(float v, float greenLift, float blueLift) => new Color32(
            Byte(v), Byte(v + greenLift), Byte(v + blueLift), 255);

        private static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        private static float Noise(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFF) / 65535f * 2f - 1f;
            }
        }
    }
}
