using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace Jimmy.Combat.Tests
{
    public sealed class ViewModelMotionTests
    {
        private const float Dt = 1f / 60f;
        private ViewModelMotionSettings settings;
        [SetUp] public void Setup() => settings = ScriptableObject.CreateInstance<ViewModelMotionSettings>();
        [TearDown] public void Teardown() => Object.DestroyImmediate(settings);

        private static ViewModelInputs Idle() => new ViewModelInputs { grounded = true, runSpeed = 10f, weight = 1f };

        private ViewModelPose Run(ViewModelMotionState state, ViewModelInputs input, float seconds)
        {
            var pose = state.LastPose;
            for (float t = 0; t < seconds; t += Dt) pose = state.Step(input, settings, Dt);
            return pose;
        }

        private static float Pitch(ViewModelPose pose) => Mathf.DeltaAngle(0, pose.rotation.eulerAngles.x);
        private static float YawOf(ViewModelPose pose) => Mathf.DeltaAngle(0, pose.rotation.eulerAngles.y);

        [Test] public void IdleSettlesAtRest()
        {
            var state = new ViewModelMotionState();
            var pose = Run(state, Idle(), 1f);
            Assert.That(pose.position.magnitude, Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(pose.rotation, Quaternion.identity), Is.LessThan(0.01f));
        }

        [Test] public void LookingRightMakesTheGunLagLeftAndSettleBack()
        {
            var state = new ViewModelMotionState();
            var turn = Idle(); turn.lookDelta = new Vector2(3f, 0f);   // 180 deg/s to the right
            var pose = Run(state, turn, 0.3f);
            Assert.That(YawOf(pose), Is.LessThan(-0.5f), "gun should trail the turn");
            Assert.That(pose.position.x, Is.LessThan(0f));
            Assert.That(Mathf.Abs(YawOf(pose)), Is.LessThanOrEqualTo(settings.maxSwayAngle + 0.5f));
            pose = Run(state, Idle(), 1.5f);
            Assert.That(Quaternion.Angle(pose.rotation, Quaternion.identity), Is.LessThan(0.05f));
        }

        // Rest position of the gun in camera space; the screen is ~1.95 m wide at that depth (85 deg FOV, 16:9).
        private static readonly Vector3 Rest = new Vector3(0.3f, -0.25f, 0.6f);
        private static Vector2 Viewport(ViewModelPose pose)
        {
            Vector3 p = pose.position + pose.rotation * Rest;
            float halfHeight = p.z * Mathf.Tan(85f * 0.5f * Mathf.Deg2Rad);
            return new Vector2(0.5f + p.x / (2f * halfHeight * 16f / 9f), 0.5f + p.y / (2f * halfHeight));
        }

        [Test] public void FastTurnsCarryTheGunAcrossTheScreenButKeepItVisible()
        {
            Vector2 After(Vector2 degreesPerSecond)
            {
                var turn = Idle(); turn.lookDelta = degreesPerSecond * Dt;
                return Viewport(Run(new ViewModelMotionState(), turn, 1f));
            }
            Vector2 right = After(new Vector2(400, 0)), left = After(new Vector2(-400, 0));
            Assert.That(left.x - right.x, Is.GreaterThan(0.14f), $"sweep {right.x:F2}..{left.x:F2}");
            foreach (var extreme in new[] { new Vector2(2000, 0), new Vector2(-2000, 0), new Vector2(0, 2000), new Vector2(0, -2000) })
            {
                var p = After(extreme);
                Assert.That(p.x, Is.InRange(0f, 1f), $"{extreme}"); Assert.That(p.y, Is.InRange(0f, 1f), $"{extreme}");
            }
        }

        [Test] public void UltrawideScreensGetProportionallyMoreHorizontalSway()
        {
            var turn = Idle(); turn.lookDelta = new Vector2(5, 0);
            var normal = Run(new ViewModelMotionState(), turn, 1f);
            turn.aspect = 32f / 9f;
            var wide = Run(new ViewModelMotionState(), turn, 1f);
            Assert.That(wide.position.x, Is.EqualTo(normal.position.x * 2f).Within(1e-3f));
        }

        [Test] public void HeavierWeaponSwaysLess()
        {
            var light = new ViewModelMotionState(); var heavy = new ViewModelMotionState();
            var turn = Idle(); turn.lookDelta = new Vector2(2f, 0f);
            var a = Run(light, turn, 0.5f);
            turn.weight = 1.6f;
            var b = Run(heavy, turn, 0.5f);
            Assert.That(Mathf.Abs(YawOf(b)), Is.LessThan(Mathf.Abs(YawOf(a))));
        }

        [Test] public void TeleportSizedLookJumpsAreIgnored()
        {
            var state = new ViewModelMotionState();
            var snap = Idle(); snap.lookDelta = new Vector2(170f, -60f);
            var pose = state.Step(snap, settings, Dt);
            Assert.That(Quaternion.Angle(pose.rotation, Quaternion.identity), Is.LessThan(0.01f));
        }

        [Test] public void RunningBobsAndStandingStillDoesNot()
        {
            var state = new ViewModelMotionState();
            var run = Idle(); run.localVelocity = new Vector3(0, 0, 10f);
            float minY = float.MaxValue, maxY = float.MinValue;
            Run(state, run, 0.5f);
            for (int i = 0; i < 90; i++) { var p = state.Step(run, settings, Dt); minY = Mathf.Min(minY, p.position.y); maxY = Mathf.Max(maxY, p.position.y); }
            Assert.That(maxY - minY, Is.GreaterThan(settings.bobAmplitude.y));
            var slide = run; slide.sliding = true;
            float phase = state.BobPhase; Run(state, slide, 0.5f);
            Assert.That(state.BobPhase, Is.EqualTo(phase), "no bob while sliding");
        }

        [Test] public void RunningSwingsAtAWalkingRhythmNotATremor()
        {
            var state = new ViewModelMotionState();
            var run = Idle(); run.localVelocity = new Vector3(0, 0, 10f);
            Run(state, run, 1.5f);
            int crossings = 0; float previous = state.Step(run, settings, Dt).position.x;
            for (int i = 0; i < 240; i++) { float x = state.Step(run, settings, Dt).position.x; if (x * previous < 0f) crossings++; previous = x; }
            Assert.That(crossings / 2f / 4f, Is.InRange(0.8f, 1.6f), "left-right swings per second at full run");
        }

        [Test] public void StartingStoppingAndReversingNeverJerkTheGun()
        {
            var state = new ViewModelMotionState();
            var input = Idle(); Vector3 last = Vector3.zero, lastStep = Vector3.zero; float worstStep = 0, worstChange = 0;
            foreach (var velocity in new[] { new Vector3(0, 0, 10), new Vector3(10, 0, 0), new Vector3(-10, 0, 0), Vector3.zero })
            {
                for (int i = 0; i < 40; i++)
                {
                    input.localVelocity = Vector3.MoveTowards(input.localVelocity, velocity, 65f * Dt);   // MovementSettings.groundAcceleration
                    var p = state.Step(input, settings, Dt).position; var step = p - last;
                    worstStep = Mathf.Max(worstStep, step.magnitude); worstChange = Mathf.Max(worstChange, (step - lastStep).magnitude);
                    last = p; lastStep = step;
                }
            }
            Assert.That(worstStep, Is.LessThan(0.008f), "metres per frame at 60 fps");
            Assert.That(worstChange, Is.LessThan(0.003f), "change of speed between two frames");
        }

        [Test] public void LandingDipsTheGunProportionallyToImpact()
        {
            float Dip(float vy)
            {
                var state = new ViewModelMotionState();
                var air = Idle(); air.grounded = false; air.localVelocity = new Vector3(0, vy, 0);
                state.Step(air, settings, Dt);
                var ground = Idle(); float min = 0;
                for (int i = 0; i < 40; i++) min = Mathf.Min(min, state.Step(ground, settings, Dt).position.y);
                return -min;
            }
            float soft = Dip(-4f), hard = Dip(-12f);
            Assert.That(hard, Is.GreaterThan(soft * 2f));
            Assert.That(hard, Is.EqualTo(12f * settings.landingDip).Within(0.35f * 12f * settings.landingDip));
        }

        [Test] public void RecoilKicksBackAndUpThenRecovers()
        {
            var state = new ViewModelMotionState();
            var shot = Idle(); shot.kick = 1f;
            const float fine = 1f / 1000f;   // the rotation spring peaks ~17 ms after the shot: sample finely
            var first = state.Step(shot, settings, fine);
            float minZ = first.position.z, minPitch = Pitch(first);
            for (int i = 0; i < 200; i++)
            {
                var p = state.Step(Idle(), settings, fine);
                minZ = Mathf.Min(minZ, p.position.z); minPitch = Mathf.Min(minPitch, Pitch(p));
            }
            Assert.That(-minZ, Is.EqualTo(settings.recoilBack).Within(settings.recoilBack * 0.25f));
            Assert.That(-minPitch, Is.EqualTo(settings.recoilPitch).Within(settings.recoilPitch * 0.25f), "negative pitch = muzzle up");
            var rest = Run(state, Idle(), 1.5f);
            Assert.That(rest.position.magnitude, Is.LessThan(1e-3f));
        }

        [Test] public void MotionIsFrameRateIndependent()
        {
            ViewModelPose Simulate(float dt)
            {
                var state = new ViewModelMotionState();
                var input = Idle(); input.localVelocity = new Vector3(4, 0, 6); input.kick = 1f;
                var pose = state.Step(input, settings, dt); input.kick = 0f;
                for (float t = dt; t < 0.4f - 1e-5f; t += dt) pose = state.Step(input, settings, dt);
                return pose;
            }
            var a = Simulate(1f / 30f); var b = Simulate(1f / 240f);
            Assert.That(Vector3.Distance(a.position, b.position), Is.LessThan(0.004f));
        }

        [Test] public void NoisyMouseInputDoesNotShakeTheGun()
        {
            float Jitter(float smoothing)
            {
                settings.inputSmoothing = smoothing;
                var state = new ViewModelMotionState();
                var input = Idle();
                float previous = 0, jitter = 0;
                for (int i = 0; i < 240; i++)
                {
                    input.lookDelta = new Vector2(i % 2 == 0 ? 0f : 4f, 0f);   // same average turn, uneven per-frame deltas
                    float yaw = YawOf(state.Step(input, settings, Dt));
                    if (i >= 120) jitter += Mathf.Abs(yaw - previous);
                    previous = yaw;
                }
                return jitter;
            }
            float raw = Jitter(0f), smooth = Jitter(0.05f);
            Assert.That(smooth, Is.LessThan(raw * 0.35f), $"raw {raw:F3} smoothed {smooth:F3}");
        }

        [Test] public void PausedFrameKeepsThePose()
        {
            var state = new ViewModelMotionState();
            var run = Idle(); run.localVelocity = new Vector3(0, 0, 8f);
            var before = Run(state, run, 0.3f);
            var paused = state.Step(run, settings, 0f);
            Assert.That(paused.position, Is.EqualTo(before.position));
        }

        [Test] public void ZeroIntensityIsStatic()
        {
            settings.intensity = 0f;
            var state = new ViewModelMotionState();
            var busy = Idle(); busy.lookDelta = new Vector2(4, 2); busy.localVelocity = new Vector3(5, 0, 10); busy.kick = 2f;
            var pose = Run(state, busy, 0.5f);
            Assert.That(pose.position.magnitude, Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(pose.rotation, Quaternion.identity), Is.LessThan(0.01f));
        }

        [Test] public void SpringImpulseGainHitsTheRequestedPeak()
        {
            foreach (float damping in new[] { 0.3f, 0.6f, 0.9f })
            {
                Vector3 x = Vector3.zero, v = Vector3.up * (2f * Mathf.PI * 10f * ViewModelMotionState.ImpulseGain(damping));
                float peak = 0;
                for (int i = 0; i < 2000; i++) { ViewModelMotionState.Spring(ref x, ref v, Vector3.zero, 10f, damping, 0.0002f); peak = Mathf.Max(peak, x.y); }
                Assert.That(peak, Is.EqualTo(1f).Within(0.01f), $"damping {damping}");
            }
        }

        [UnityTest] public IEnumerator HeldWeaponRidesTheViewModelRig()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null; yield return null;
            var combat = Object.FindAnyObjectByType<PlayerCombat>(); combat.Initialize();
            Assert.That(combat.EquippedInstance, Is.Not.Null);
            var weapon = combat.EquippedInstance.transform;
            var rig = weapon.parent != null ? weapon.parent.GetComponent<ViewModelRig>() : null;
            Assert.That(rig, Is.Not.Null, "held weapon should be parented to the viewmodel rig");
            var camera = combat.GetComponent<Jimmy.Movement.FpsInputView>().playerCamera.transform;
            Assert.That(rig.transform.parent, Is.EqualTo(camera));
            Assert.That(camera.GetComponentsInChildren<ViewModelRig>(true).Length, Is.EqualTo(1));
            Assert.That(rig.transform.localPosition.magnitude, Is.LessThanOrEqualTo(rig.ActiveSettings.maxOffset + rig.ActiveSettings.maxSwayOffset * 1.5f));
            Assert.That(Vector3.Distance(combat.EquippedInstance.MuzzlePosition, camera.position), Is.LessThan(1.5f));
            yield return new ExitPlayMode();
            LogAssert.NoUnexpectedReceived();
        }
    }
}
