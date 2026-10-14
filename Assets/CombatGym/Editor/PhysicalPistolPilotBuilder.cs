using UnityEditor;
using UnityEngine;
namespace Jimmy.Combat.Editor
{
    public static class PhysicalPistolPilotBuilder
    {
        public const string SettingsPath = "Assets/CombatGym/Resources/PhysicalPistolPilot.asset";
        [MenuItem("Jimmy/Movement Gym/Create Physical Pistol Pilot Settings")]
        public static void CreateSettings()
        {
            if (!AssetDatabase.IsValidFolder("Assets/CombatGym/Resources")) AssetDatabase.CreateFolder("Assets/CombatGym", "Resources");
            if (AssetDatabase.LoadAssetAtPath<PhysicalWeaponSettings>(SettingsPath) == null)
            {
                var settings = ScriptableObject.CreateInstance<PhysicalWeaponSettings>();
                settings.pistol = AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/CombatGym/Settings/Pistol.asset");
                settings.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/CombatGym/Materials/Steel.mat");
                AssetDatabase.CreateAsset(settings, SettingsPath); AssetDatabase.SaveAssets();
            }
            Debug.Log("PHYSICAL_PISTOL_PILOT_READY");
        }
    }
}
