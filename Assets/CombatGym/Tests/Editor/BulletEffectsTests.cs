using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Jimmy.Combat.Tests
{
    public sealed class BulletEffectsTests
    {
        [Test] public void EveryLoadoutHasCompleteBulletEffects()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:CombatTuning"))
            {
                var tuning = AssetDatabase.LoadAssetAtPath<CombatTuning>(AssetDatabase.GUIDToAssetPath(guid));
                var e = tuning.bulletEffects;
                Assert.IsNotNull(e, tuning.name + ": run Jimmy > Combat > Build Bullet Effects");
                foreach (var material in new[] { e.streak, e.glow, e.flash, e.smoke, e.hole })
                { Assert.IsNotNull(material); Assert.IsNotNull(material.GetTexture("_BaseMap"), material.name); Assert.That(material.shader.name, Does.Contain("Particles/Unlit")); }
            }
        }

        [UnityTest] public IEnumerator BulletFliesThenLeavesAHoleThatFollowsAndDiesWithItsSurface()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null; yield return null;
            var fx = CombatEffects.Instance.Bullets;
            Assert.IsNotNull(fx);
            int before = fx.ActiveHoles;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0, 200, 10);
            Vector3 start = new Vector3(0, 200, 0), hit = new Vector3(0, 200, 9.5f);
            fx.Fire(start, hit, new BulletImpact(hit, Vector3.back, Vector3.forward, wall.GetComponent<Collider>()), false, 1f);
            Assert.That(fx.ActiveBullets, Is.EqualTo(1));
            Assert.That(fx.ActiveHoles, Is.EqualTo(before), "no impact before the bullet arrives");
            for (float t = 0; t < 0.6f; t += Time.deltaTime) yield return null;
            Assert.That(fx.ActiveBullets, Is.EqualTo(0));
            Assert.That(fx.ActiveHoles, Is.EqualTo(before + 1));
            wall.GetComponent<Collider>().enabled = false;
            yield return null; yield return null;
            Assert.That(fx.ActiveHoles, Is.EqualTo(before), "a broken surface takes its holes with it");
            Object.Destroy(wall);
            yield return new ExitPlayMode();
            LogAssert.NoUnexpectedReceived();
        }
    }
}
