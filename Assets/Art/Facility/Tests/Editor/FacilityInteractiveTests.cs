using System.Collections.Generic;
using Jimmy.Combat;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Jimmy.Facility.Tests
{
    // Door + window behaviour driven directly (Tick / Smash); no physics simulation, no assets on disk.
    public sealed class FacilityInteractiveTests
    {
        private const float Eps = 1e-4f;
        private readonly List<Object> owned = new List<Object>();

        [SetUp] public void Setup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var o in owned) if (o != null) Object.DestroyImmediate(o);
            owned.Clear();
        }

        private Material Mat(string name)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Hidden/InternalErrorShader")) { name = name };
            owned.Add(m);
            return m;
        }

        private FacilityDoor Door(FacilityDoorMode mode, out Renderer indicator)
        {
            var door = new GameObject("Door").AddComponent<FacilityDoor>();
            door.mode = mode;
            door.slats = new Transform[3];
            door.slatTravel = new[] { 3f, 2f, 1f };
            for (int i = 0; i < 3; i++)
            {
                var slat = new GameObject("Slat " + i).transform;
                slat.SetParent(door.transform, false);
                slat.localPosition = new Vector3(2f, i, 0f);
                door.slats[i] = slat;
            }
            indicator = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();
            indicator.transform.SetParent(door.transform, false);
            door.indicators = new[] { new FacilityIndicator { renderer = indicator, materialIndex = 0 } };
            door.lockedMaterial = Mat("Red"); door.closedMaterial = Mat("Orange"); door.openMaterial = Mat("Green");
            door.obstacle = door.gameObject.AddComponent<NavMeshObstacle>();
            return door;
        }

        [Test]
        public void EaseIsSmoothAndBounded()
        {
            Assert.AreEqual(0f, FacilityDoor.Ease(-1f), Eps);
            Assert.AreEqual(0.5f, FacilityDoor.Ease(0.5f), Eps);
            Assert.AreEqual(1f, FacilityDoor.Ease(2f), Eps);
            Assert.Less(FacilityDoor.Ease(0.1f), 0.1f, "slow start");
            Assert.AreEqual(0.5f, FacilityDoor.Step(0f, 1f, 0.25f, 0.5f), Eps);
        }

        [Test]
        public void ProximityDoorOpensInHalfASecondAndClosesBehind()
        {
            var door = Door(FacilityDoorMode.Proximity, out var indicator);
            int opened = 0, closed = 0;
            door.Opened += () => opened++; door.Closed += () => closed++;
            door.Tick(0f, false, false);
            Assert.IsTrue(door.IsFullyClosed);
            Assert.IsTrue(door.obstacle.enabled, "closed door carves");
            Assert.AreEqual("Orange", indicator.sharedMaterial.name);

            door.Tick(0.25f, true, false);
            Assert.AreEqual(0.5f, door.Openness, Eps);
            Assert.AreEqual(1.5f, door.slats[0].localPosition.y, Eps, "bottom slat travels 3 m, eased");
            Assert.AreEqual(2.5f, door.slats[2].localPosition.y, Eps, "top slat travels 1 m");
            Assert.AreEqual("Green", indicator.sharedMaterial.name);

            door.Tick(0.25f, true, false);
            Assert.IsTrue(door.IsFullyOpen); Assert.AreEqual(1, opened);
            Assert.IsFalse(door.obstacle.enabled, "fully open door lets agents through");
            Assert.AreEqual(3f, door.slats[0].localPosition.y, Eps);

            door.Tick(0.6f, false, true);
            Assert.IsTrue(door.IsFullyOpen, "never closes on someone in the doorway");
            door.Tick(0.6f, false, false);
            Assert.IsTrue(door.IsFullyClosed); Assert.AreEqual(1, closed);
            Assert.AreEqual(0f, door.slats[0].localPosition.y, Eps);
        }

        [Test]
        public void ManualLockdownStaysRedUntilUnlocked()
        {
            var door = Door(FacilityDoorMode.Lockdown, out var indicator);
            door.lockedAtStart = true;
            door.Tick(1f, true, false);
            Assert.IsTrue(door.IsLocked); Assert.IsTrue(door.IsFullyClosed, "presence does not open a locked door");
            Assert.AreEqual("Red", indicator.sharedMaterial.name);
            Assert.IsTrue(door.obstacle.enabled);

            door.Unlock();
            door.Tick(0.6f, false, false);
            Assert.IsFalse(door.IsLocked); Assert.IsTrue(door.IsFullyOpen, "unlocked lockdown door stays open");
            door.Lock();
            door.Tick(0.6f, false, false);
            Assert.IsTrue(door.IsFullyClosed);
        }

        [Test]
        public void EncounterExitDoorOpensWhenTheArenaIsCleared()
        {
            var director = new GameObject("Encounter").AddComponent<EncounterDirector>();
            director.showHud = false;
            var exit = Door(FacilityDoorMode.Lockdown, out _);
            exit.encounter = director;                      // defaults: locked until cleared
            var entry = Door(FacilityDoorMode.Lockdown, out _);
            entry.encounter = director; entry.lockUntilEncounterCleared = false; entry.proximityWhenUnlocked = true;

            exit.Tick(0.6f, true, false); entry.Tick(0.6f, true, false);
            Assert.IsTrue(exit.IsLocked, "exit locked before the fight");
            Assert.IsTrue(entry.IsFullyOpen, "entry lets the player in");

            director.Tick(0f);
            Assert.IsTrue(director.Begin(new GameObject("Player").transform));
            exit.Tick(0.6f, true, false); entry.Tick(0.6f, false, false);
            Assert.IsTrue(exit.IsLocked); Assert.IsTrue(entry.IsLocked); Assert.IsTrue(entry.IsFullyClosed, "entry seals behind the player");

            for (int i = 1; i <= 3 && director.State != EncounterState.Cleared; i++) director.Tick(i * 0.1f);
            Assert.AreEqual(EncounterState.Cleared, director.State);
            exit.Tick(0.6f, false, false);
            Assert.IsFalse(exit.IsLocked); Assert.IsTrue(exit.IsFullyOpen, "EncounterDirector clear opens the exit");
        }

        [Test]
        public void EncounterLockRules()
        {
            Assert.IsTrue(FacilityDoor.EncounterLocks(EncounterState.Idle, true, true));
            Assert.IsFalse(FacilityDoor.EncounterLocks(EncounterState.Idle, false, true));
            Assert.IsTrue(FacilityDoor.EncounterLocks(EncounterState.Running, false, true));
            Assert.IsFalse(FacilityDoor.EncounterLocks(EncounterState.Cleared, true, true));
        }

        private FacilityGlassImpact Window(out Breakable breakable, out Collider pane)
        {
            var glass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glass.transform.position = new Vector3(2f, 2f, 0f);
            glass.transform.localScale = new Vector3(2.4f, 1.6f, 0.1f);
            pane = glass.GetComponent<Collider>();
            breakable = glass.AddComponent<Breakable>();
            breakable.settings = ScriptableObject.CreateInstance<DestructibleSettings>(); owned.Add(breakable.settings);
            breakable.settings.health = 1f;
            breakable.intactRenderer = glass.GetComponent<Renderer>();
            breakable.intactCollider = pane;
            var shards = new List<Rigidbody>();
            for (int i = 0; i < 4; i++)
            {
                var shard = new GameObject("Shard " + i);
                shard.transform.SetParent(glass.transform, false);
                shard.AddComponent<BoxCollider>();
                var body = shard.AddComponent<Rigidbody>(); body.isKinematic = true;
                shard.SetActive(false);
                shards.Add(body);
            }
            breakable.fragments = shards.ToArray();
            var sensorObject = new GameObject("Shatter Sensor");
            sensorObject.transform.position = glass.transform.position;
            var sensor = sensorObject.AddComponent<BoxCollider>(); sensor.isTrigger = true; sensor.size = new Vector3(2.4f, 1.6f, 1.8f);
            var impact = sensorObject.AddComponent<FacilityGlassImpact>();
            impact.breakable = breakable; impact.sensor = sensor; impact.paneSize = new Vector2(2.4f, 1.6f);
            return impact;
        }

        [Test]
        public void OnlyFastHeadOnImpactsInsideThePaneShatter()
        {
            var impact = Window(out _, out _);
            var inFront = new Vector3(2f, 2.1f, -0.6f);
            Assert.IsTrue(impact.ShouldShatter(new Vector3(0, 0, 9f), inFront, true), "sprint-jump through");
            Assert.IsTrue(impact.ShouldShatter(new Vector3(0, 0, -9f), new Vector3(2f, 2.1f, 0.6f), true), "from the other side");
            Assert.IsFalse(impact.ShouldShatter(new Vector3(0, 0, 4f), inFront, true), "walking into it");
            Assert.IsFalse(impact.ShouldShatter(new Vector3(9f, 0, 0.5f), inFront, true), "wall-running along it");
            Assert.IsFalse(impact.ShouldShatter(new Vector3(0, 0, -9f), inFront, true), "moving away");
            Assert.IsFalse(impact.ShouldShatter(new Vector3(0, 0, 9f), new Vector3(2f, 0.9f, -0.6f), true), "body below the sill");
            Assert.IsTrue(impact.ShouldShatter(new Vector3(0, 0, 5.5f), inFront, false), "thrown weapon threshold");
            Assert.IsFalse(impact.ShouldShatter(new Vector3(0, 0, 5.5f), inFront, true), "player needs more speed");
        }

        [Test]
        public void SmashReleasesShardsDisablesColliderAndSensor()
        {
            var impact = Window(out var breakable, out var pane);
            Assert.IsTrue(impact.Smash(new Vector3(0, 0, 10f), new Vector3(2f, 2f, 0f), null));
            Assert.IsTrue(breakable.IsBroken);
            Assert.IsFalse(pane.enabled, "player passes through");
            Assert.IsFalse(impact.sensor.enabled);
            foreach (var shard in breakable.fragments)
            {
                Assert.IsTrue(shard.gameObject.activeSelf);
                Assert.IsFalse(shard.isKinematic);
            }
            Assert.IsFalse(impact.Smash(new Vector3(0, 0, 10f), Vector3.zero, null), "breaks once");
        }

        [Test]
        public void BulletDamageStillBreaksThroughBreakable()
        {
            var impact = Window(out var breakable, out var pane);
            var target = pane.GetComponentInParent<IDamageable>();   // what hitscan / explosions resolve from the collider
            Assert.IsNotNull(target);
            Assert.IsTrue(target.ReceiveDamage(new DamageHit(10f, pane.bounds.center, Vector3.forward)));
            Assert.IsTrue(breakable.IsBroken);
            Assert.IsTrue(impact.IsBroken);
        }
    }
}
