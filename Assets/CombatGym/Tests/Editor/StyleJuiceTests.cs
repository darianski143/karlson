using System.Collections;
using Jimmy.Movement;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace Jimmy.Combat.Tests
{
    public sealed class StyleJuiceTests
    {
        [TestCase(DamageCause.Bullet, MovementState.Grounded, true, KillStyle.Base)]
        [TestCase(DamageCause.Bullet, MovementState.Sliding, true, KillStyle.Slide)]
        [TestCase(DamageCause.Bullet, MovementState.Airborne, false, KillStyle.Air)]
        [TestCase(DamageCause.Bullet, MovementState.WallRunningLeft, false, KillStyle.Wallrun)]
        [TestCase(DamageCause.Bullet, MovementState.WallRunningRight, false, KillStyle.Wallrun)]
        [TestCase(DamageCause.GunThrow, MovementState.WallRunningLeft, false, KillStyle.GunThrow)]
        [TestCase(DamageCause.Explosion, MovementState.Sliding, true, KillStyle.Slide)]
        public void StylePriority(DamageCause cause, MovementState state, bool grounded, KillStyle expected)
        { Assert.That(CombatScoreDirector.Classify(cause,state,grounded), Is.EqualTo(expected)); }

        [Test] public void ComboCapsAndExpiresAtBoundaryWithoutLosingTotal()
        {
            var obj = new GameObject("Score"); var score = obj.AddComponent<CombatScoreDirector>();
            var settings = ScriptableObject.CreateInstance<CombatTuning>(); score.settings = settings;
            try
            {
                Assert.That(score.Award(KillStyle.Base,0).Points, Is.EqualTo(50));
                Assert.That(score.Award(KillStyle.Slide,1).Points, Is.EqualTo(150));
                Assert.That(score.Award(KillStyle.GunThrow,2).Points, Is.EqualTo(300));
                Assert.That(score.Award(KillStyle.Wallrun,3).Points, Is.EqualTo(250));
                Assert.That(score.Award(KillStyle.Air,5.5f).Points, Is.EqualTo(75));
                Assert.That(score.Total, Is.EqualTo(825));
                Assert.That(score.Streak, Is.EqualTo(1));
                Assert.That(score.Feed.Count, Is.EqualTo(settings.maximumFeedEntries));
                score.ResetScore(); Assert.That(score.Total, Is.Zero); Assert.That(score.Feed, Is.Empty);
            }
            finally { Object.DestroyImmediate(obj); Object.DestroyImmediate(settings); }
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            TimeDirector.Instance?.Restore();
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
        private static IEnumerator Advance(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until) yield return null;
        }
        private static CombatHealth Enemy(Vector3 position)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Capsule); obj.name = "Style target"; obj.transform.position = position;
            var health = obj.AddComponent<CombatHealth>();
            health.settings = ScriptableObject.CreateInstance<HealthSettings>(); health.settings.maximumHealth = 10; health.Initialize();
            obj.AddComponent<CombatEnemy>();
            var body = obj.GetComponent<Rigidbody>(); body.isKinematic = true; body.constraints = RigidbodyConstraints.FreezeAll;
            return health;
        }
        [UnityTest] public IEnumerator LethalHitsCreditOnceAndCorpseReceivesDirectionalImpulse()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var player = Object.FindAnyObjectByType<PlayerCombat>(); player.Initialize();
            var view = player.GetComponent<FpsInputView>(); view.enabled = false;
            var score = player.GetComponent<CombatScoreDirector>(); score.ResetScore();
            var enemy = Enemy(new Vector3(120,30,0)); var body = enemy.GetComponent<Rigidbody>();
            int awards = 0; score.Scored += _ => awards++;
            var hit = new DamageHit(20, enemy.transform.position, Vector3.forward, player.gameObject, cause: DamageCause.GunThrow);
            Assert.That(CombatQueries.Deliver(enemy.GetComponent<Collider>(), hit, Vector3.forward * 8), Is.True);
            Assert.That(score.Total, Is.EqualTo(150)); Assert.That(awards, Is.EqualTo(1));
            Assert.That(body.isKinematic, Is.False); Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints.None));
            Assert.That(enemy.ReceiveDamage(hit), Is.False); Assert.That(awards, Is.EqualTo(1));
            yield return Advance(0.07f);
            Assert.That(body.linearVelocity.z, Is.EqualTo(8).Within(0.1f), "Lethal impulse must be applied once.");
            var environmental = Enemy(new Vector3(125,30,0));
            environmental.ReceiveDamage(new DamageHit(20, environmental.transform.position, Vector3.right));
            Assert.That(awards, Is.EqualTo(1), "Unattributed deaths do not score.");
            var nonEnemy = new GameObject("Destructible health").AddComponent<CombatHealth>();
            nonEnemy.settings = enemy.settings; nonEnemy.Initialize(); nonEnemy.ReceiveDamage(hit);
            Assert.That(awards, Is.EqualTo(1), "Only enemies score.");
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator ProceduralShakeReturnsToOriginalPoseAndCanBeDisabled()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var obj = new GameObject("Feedback"); var feedback = obj.AddComponent<CombatFeedback>();
            feedback.settings = ScriptableObject.CreateInstance<CombatTuning>();
            feedback.playerCamera = new GameObject("Camera").AddComponent<Camera>();
            feedback.playerCamera.transform.SetParent(obj.transform);
            var position = new Vector3(0.2f,1.6f,0.1f); var rotation = Quaternion.Euler(15,32,4);
            feedback.playerCamera.transform.SetLocalPositionAndRotation(position,rotation);
            feedback.TriggerShake(1,0.3f);
            yield return Advance(0.08f);
            Assert.That(Vector3.Distance(position,feedback.playerCamera.transform.localPosition), Is.GreaterThan(0.00001f));
            yield return Advance(0.4f);
            Assert.That(Vector3.Distance(position,feedback.playerCamera.transform.localPosition), Is.LessThan(0.00001f));
            Assert.That(Quaternion.Angle(rotation,feedback.playerCamera.transform.localRotation), Is.LessThan(0.01f));
            feedback.settings.cameraIntensity = 0; feedback.TriggerShake(2,0.5f);
            yield return Advance(0.05f);
            Assert.That(Vector3.Distance(position,feedback.playerCamera.transform.localPosition), Is.LessThan(0.00001f));
            feedback.settings.cameraIntensity = 1; feedback.TriggerShake(2,0.5f);
            yield return Advance(0.05f); feedback.enabled = false;
            Assert.That(Quaternion.Angle(rotation,feedback.playerCamera.transform.localRotation), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(position,feedback.playerCamera.transform.localPosition), Is.LessThan(0.00001f));
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator ShotsThrowsAndExplosionsTriggerConfiguredShake()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var player = Object.FindAnyObjectByType<PlayerCombat>(); player.Initialize();
            var feedback = player.feedback;
            feedback.Fired(0);
            Assert.That(feedback.ActiveShake, Is.EqualTo(feedback.settings.shotShake));
            var blast = ScriptableObject.CreateInstance<ExplosionSettings>(); blast.damage = 0; blast.impulse = 0;
            ExplosionService.Detonate(player.transform.position,blast,player.gameObject);
            Assert.That(feedback.ActiveShake, Is.EqualTo(feedback.settings.explosionShake));
            yield return Advance(feedback.settings.explosionShakeDuration + 0.1f);
            player.GetComponent<FpsInputView>().enabled = false;
            var motor = player.GetComponent<RigidbodyMotor>(); motor.Teleport(new Vector3(80,20,0));
            player.transform.position = motor.GetComponent<Rigidbody>().position; Physics.SyncTransforms();
            var gun = player.EquippedInstance; Assert.That(player.TryThrow(Time.time), Is.True);
            gun.Body.interpolation = RigidbodyInterpolation.None;
            gun.transform.position = new Vector3(-6,1,-6); gun.Body.position = gun.transform.position;
            gun.Body.linearVelocity = Vector3.down * 3; Physics.SyncTransforms();
            bool shakeSeen = false; double until = Time.realtimeSinceStartupAsDouble + 2;
            while (gun.IsDangerous && Time.realtimeSinceStartupAsDouble < until)
            { yield return null; shakeSeen |= feedback.ActiveShake >= feedback.settings.throwShake; }
            Assert.That(gun.IsDangerous, Is.False); Assert.That(shakeSeen, Is.True);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
