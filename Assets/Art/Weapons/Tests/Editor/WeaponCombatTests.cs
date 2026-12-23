using System;
using System.Collections.Generic;
using Jimmy.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jimmy.Weapons.Tests
{
    // Tracer origin / end, heavy flip reload and muzzle sockets on the real generated prefabs.
    public sealed class WeaponCombatTests
    {
        private const float Eps = 1e-3f;
        private readonly List<Object> owned = new List<Object>();

        [SetUp] public void Setup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var o in owned) if (o != null) Object.DestroyImmediate(o);
            owned.Clear();
        }

        private WeaponDefinition Definition()
        {
            var d = ScriptableObject.CreateInstance<WeaponDefinition>();
            owned.Add(d);
            d.kind = WeaponKind.Pistol; d.range = 100f; d.damage = 10f;
            return d;
        }

        private static List<(Vector3 start, Vector3 end)> Capture(Action shoot)
        {
            var segments = new List<(Vector3, Vector3)>();
            Action<Vector3, Vector3> handler = (a, b) => segments.Add((a, b));
            WeaponPhysics.TraceEmitted += handler;
            try { shoot(); }
            finally { WeaponPhysics.TraceEmitted -= handler; }
            return segments;
        }

        [Test]
        public void TracerRunsFromTheMuzzleToTheCrosshairHit()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.5f, 10f);
            wall.transform.localScale = new Vector3(4f, 4f, 1f);
            Physics.SyncTransforms();
            var muzzle = new Vector3(0.3f, 1.25f, 0.75f);
            var aim = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);    // camera centre = crosshair
            var segments = Capture(() => WeaponPhysics.Hitscan(Definition(), aim, null, muzzle));
            Assert.AreEqual(1, segments.Count);
            Assert.That(Vector3.Distance(segments[0].start, muzzle), Is.LessThan(Eps), "tracer starts at MuzzlePoint");
            Assert.That(Vector3.Distance(segments[0].end, new Vector3(0f, 1.5f, 9.5f)), Is.LessThan(Eps), "ends where the crosshair ray hit");
        }

        [Test]
        public void MissedShotTracerEndsAtAimRange()
        {
            var muzzle = new Vector3(0.3f, 1.25f, 0.75f);
            var aim = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.up);
            var d = Definition();
            var segments = Capture(() => WeaponPhysics.Hitscan(d, aim, null, muzzle));
            Assert.That(Vector3.Distance(segments[0].start, muzzle), Is.LessThan(Eps));
            Assert.That(Vector3.Distance(segments[0].end, aim.origin + aim.direction * d.range), Is.LessThan(Eps));
        }

        [Test]
        public void EveryShotgunPelletTracerStartsAtTheMuzzle()
        {
            var d = Definition(); d.kind = WeaponKind.Shotgun; d.pellets = 8; d.spreadDegrees = 4f;
            var muzzle = new Vector3(0.2f, 1.3f, 0.9f);
            var segments = Capture(() => WeaponPhysics.Hitscan(d, new Ray(new Vector3(0, 1.5f, 0), Vector3.forward), null, muzzle));
            Assert.AreEqual(8, segments.Count);
            foreach (var s in segments) Assert.That(Vector3.Distance(s.start, muzzle), Is.LessThan(Eps));
        }

        private static WeaponRuntimeState Held(WeaponDefinition d, int rounds)
        {
            var state = new WeaponRuntimeState(d);
            Assert.IsTrue(state.TryTransition(WeaponActionKind.Pickup, Guid.NewGuid(), 0, out _));
            Assert.IsTrue(state.SetAmmoSnapshot(rounds, 0));
            return state;
        }

        [Test]
        public void HeavyFlipRefillsTheRifleInOneTurnOfThreeQuartersOfASecond()
        {
            var d = Definition(); d.magazineCapacity = 20; d.flipSpeed = 480f; d.roundsPerFlip = 20;
            var state = Held(d, 3);
            Assert.IsTrue(state.BeginReload());
            Assert.AreEqual(0, state.AdvanceReload(0.5f), "no ammo for a partial turn");
            Assert.AreEqual(17, state.AdvanceReload(0.26f), "one 360 degree turn tops the magazine up");
            Assert.AreEqual(20, state.MagazineRounds);
            Assert.IsFalse(state.IsReloading, "reload ends when full");
            Assert.That(360f / d.flipSpeed, Is.InRange(0.6f, 0.8f), "flip duration");
        }

        [Test]
        public void ClassicFlipStillAddsOneRoundPerTurn()
        {
            var d = Definition(); d.magazineCapacity = 6; d.flipSpeed = 720f;   // roundsPerFlip defaults to 1
            var state = Held(d, 0);
            Assert.IsTrue(state.BeginReload());
            Assert.AreEqual(2, state.AdvanceReload(1f));
            Assert.AreEqual(2, state.MagazineRounds);
        }

        [Test]
        public void PhysicalWeaponMuzzleUsesTheModelSocketOrTheFrontFace()
        {
            var settings = ScriptableObject.CreateInstance<PhysicalWeaponSettings>(); owned.Add(settings);
            var d = Definition(); d.bodySize = new Vector3(0.06f, 0.2f, 0.4f);

            var bare = new GameObject("Bare");
            bare.AddComponent<Rigidbody>(); bare.AddComponent<BoxCollider>();
            var bareWeapon = bare.AddComponent<PhysicalWeapon>();
            bareWeapon.Initialize(settings, d);
            bare.transform.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0));
            Assert.That(Vector3.Distance(bareWeapon.MuzzlePosition, bare.transform.TransformPoint(0, 0, 0.2f)), Is.LessThan(Eps));

            var go = new GameObject("Modelled");
            go.AddComponent<Rigidbody>(); go.AddComponent<BoxCollider>();
            var weapon = go.AddComponent<PhysicalWeapon>();
            weapon.Initialize(settings, d);
            var visual = new GameObject("Weapon_Test");
            visual.transform.SetParent(go.transform, false);
            var sockets = visual.AddComponent<WeaponSockets>();
            sockets.muzzle = new GameObject("MuzzlePoint").transform;
            sockets.muzzle.SetParent(visual.transform, false);
            sockets.muzzle.localPosition = new Vector3(0f, 0.05f, 0.21f);
            go.transform.SetPositionAndRotation(new Vector3(-4, 1, 7), Quaternion.Euler(10, -30, 0));
            Assert.That(Vector3.Distance(weapon.MuzzlePosition, sockets.muzzle.position), Is.LessThan(Eps));
        }

        [TestCase("Weapon_Pistol")]
        [TestCase("Weapon_Rifle")]
        [TestCase("Weapon_Shotgun")]
        public void GeneratedPrefabKeepsTheBarrelOnPlusZ(string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Prefabs/Weapons/{name}.prefab");
            if (prefab == null) Assert.Ignore($"{name} not generated yet (Jimmy > Weapons > Build Weapon Visuals).");
            var sockets = prefab.GetComponent<WeaponSockets>();
            var box = prefab.GetComponent<BoxCollider>();
            Assert.IsNotNull(sockets); Assert.IsNotNull(box); Assert.IsNotNull(sockets.muzzle); Assert.IsNotNull(sockets.grip);
            Assert.Greater(box.size.z, box.size.y, "length along Z");
            Assert.Greater(box.size.y, box.size.x, "height along Y, width along X");

            var muzzle = sockets.muzzle.localPosition;
            Assert.Greater(Vector3.Dot(sockets.muzzle.localRotation * Vector3.forward, Vector3.forward), 0.999f, "muzzle points +Z");
            Assert.Greater(muzzle.z, 0.45f * box.size.z, "muzzle on the front face");
            Assert.Less(Mathf.Abs(muzzle.x), 0.01f, "muzzle on the centre line");
            Assert.Less(sockets.grip.localPosition.z, 0f, "grip behind the centre");

            // The visible mesh must actually end at the muzzle: no flipped / rotated import.
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var renderers = instance.GetComponentsInChildren<Renderer>();
            Assert.IsNotEmpty(renderers);
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            Assert.That(bounds.max.z, Is.EqualTo(box.size.z * 0.5f).Within(0.02f), "mesh front = box front");
            Assert.That(bounds.min.z, Is.EqualTo(-box.size.z * 0.5f).Within(0.02f), "mesh back = box back");
            Assert.That(muzzle.y, Is.InRange(bounds.min.y, bounds.max.y));
        }
    }
}
