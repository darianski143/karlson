using System.Linq;
using Jimmy.Combat;
using Jimmy.Weapons.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Jimmy.Weapons.Tests
{
    public sealed class WeaponFireAnimationTests
    {
        private const float Dt = 1f / 120f;
        private WeaponFireAnimation animation;
        [SetUp] public void Setup() => animation = ScriptableObject.CreateInstance<WeaponFireAnimation>();
        [TearDown] public void Teardown() => Object.DestroyImmediate(animation);

        private static void Run(WeaponFireState s, WeaponFireAnimation a, float seconds, bool empty = false)
        { for (float t = 0; t < seconds; t += Dt) s.Step(a, Dt, empty); }

        private static readonly (string weapon, System.Action<WeaponFireAnimation> preset)[] Presets =
        {
            ("Pistol", WeaponFirePresets.Pistol), ("Rifle", WeaponFirePresets.Rifle),
            ("Shotgun", WeaponFirePresets.Shotgun), ("Grenade launcher", WeaponFirePresets.GrenadeLauncher),
        };

        [Test] public void EveryPresetKicksBackAndUpAndReturnsToRestBeforeTheNextShot([Values(0, 1, 2, 3)] int index)
        {
            var (weapon, preset) = Presets[index]; preset(animation);
            var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{WeaponVisualSpecs.Settings}/{weapon}.asset");
            Assert.IsNotNull(definition);
            Assert.LessOrEqual(animation.Duration, definition.shotInterval, "animation fits between shots");
            var state = new WeaponFireState(); state.Fire(animation);
            float back = 0, up = 0;
            for (float t = 0; t < 0.08f; t += Dt) { state.Step(animation, Dt, false); back = Mathf.Min(back, state.BodyPosition.z); up = Mathf.Min(up, state.BodyEuler.x); }
            Assert.Less(back, -0.01f); Assert.Less(up, -1f);
            Run(state, animation, animation.Duration);
            Assert.Less(state.BodyPosition.magnitude, 1e-3f); Assert.Less(state.BodyEuler.magnitude, 1e-2f);
            foreach (float value in state.PartValues) Assert.AreEqual(0f, value, 1e-3f);
        }

        [Test] public void EachWeaponMovesDifferently()
        {
            var peaks = Presets.Select(p =>
            {
                p.preset(animation); var s = new WeaponFireState(); s.Fire(animation); float up = 0;
                for (float t = 0; t < 0.1f; t += Dt) { s.Step(animation, Dt, false); up = Mathf.Max(up, -s.BodyEuler.x); }
                return up;
            }).ToArray();
            Assert.Less(peaks[1], peaks[0], "rifle climbs less per shot than the pistol");
            Assert.Greater(peaks[3], peaks[2], "launcher heaves the most");
        }

        [Test] public void PistolSlideLocksBackOnEmptyAndReleasesWhenLoaded()
        {
            WeaponFirePresets.Pistol(animation);
            var state = new WeaponFireState(); state.Fire(animation);
            Run(state, animation, 1f, true);
            Assert.AreEqual(1f, state.PartValues[0], 1e-3f, "locked back");
            Run(state, animation, 0.2f, false);
            Assert.AreEqual(0f, state.PartValues[0], 1e-3f, "slide goes forward once a round is loaded");
        }

        [Test] public void AnEmptyGunThatNeverFiredKeepsItsSlideForward()
        {
            WeaponFirePresets.Pistol(animation);
            var state = new WeaponFireState(); Run(state, animation, 0.5f, true);
            Assert.AreEqual(0f, state.PartValues[0]);
        }

        [Test] public void PumpWaitsForTheBlastThenRacks()
        {
            WeaponFirePresets.Shotgun(animation);
            var state = new WeaponFireState(); state.Fire(animation);
            Run(state, animation, 0.2f); Assert.AreEqual(0f, state.PartValues[0], 1e-3f);
            Run(state, animation, 0.18f); Assert.Greater(state.PartValues[0], 0.95f);
        }

        [Test] public void InterruptingShotDoesNotSnapThePose()
        {
            WeaponFirePresets.Shotgun(animation);
            var state = new WeaponFireState(); state.Fire(animation); Run(state, animation, 0.36f);
            var before = state.BodyEuler; float pump = state.PartValues[0];
            state.Fire(animation); state.Step(animation, 0.0005f, false);
            Assert.Less((state.BodyEuler - before).magnitude, 0.6f);
            Assert.AreEqual(pump, state.PartValues[0], 0.05f);
        }

        [Test] public void DefinitionsAndPrefabsHaveTheirMovingParts([Values("Pistol", "Rifle", "Shotgun")] string weapon)
        {
            var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{WeaponVisualSpecs.Settings}/{weapon}.asset");
            if (definition.fireAnimation == null) Assert.Ignore("Run Jimmy > Weapons > Build Weapon Visuals.");
            var names = definition.viewModelPrefab.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToArray();
            foreach (var track in definition.fireAnimation.parts)
                foreach (var part in track.parts)
                    Assert.IsTrue(names.Any(n => n.StartsWith(part, System.StringComparison.Ordinal)), $"{weapon}: no part named {part}*");
            Assert.IsNotNull(definition.viewModelPrefab.GetComponent<WeaponSockets>().eject);
        }

        [Test] public void AnimatorMovesAPartAlongTheBarrelWhateverTheModelRotation()
        {
            WeaponFirePresets.Pistol(animation);
            var definition = ScriptableObject.CreateInstance<WeaponDefinition>(); definition.fireAnimation = animation;
            var model = new GameObject("Model").transform; var slide = new GameObject("Slide").transform; slide.SetParent(model, false);
            var root = new GameObject("Weapon"); model.SetParent(root.transform, false);
            model.localRotation = Quaternion.Euler(-90, 0, 90); model.localScale = Vector3.one * 0.0645f;
            root.transform.SetPositionAndRotation(new Vector3(3, 1, -2), Quaternion.Euler(20, 70, 5));
            try
            {
                Assert.AreEqual(0, WeaponFireAnimator.TrackFor(animation, "Slide"));
                Assert.AreEqual(-1, WeaponFireAnimator.TrackFor(animation, "Model"));
                var toParent = slide.parent.worldToLocalMatrix * root.transform.localToWorldMatrix;
                slide.localPosition += toParent.MultiplyVector(animation.parts[0].travel);
                var moved = root.transform.InverseTransformPoint(slide.position);
                Assert.Less((moved - animation.parts[0].travel).magnitude, 1e-4f);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(definition); }
        }
    }
}
