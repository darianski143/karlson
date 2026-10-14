using System.Collections;
using UnityEngine;
namespace Jimmy.Combat
{
    public sealed class TimeDirector : MonoBehaviour
    {
        public static TimeDirector Instance { get; private set; }
        public TimeSettings settings;
        public bool IsSlowed { get; private set; }
        public bool IsHitStopped { get; private set; }
        private float baselineScale, baselineStep, restoreAt, cooldownUntil, slowScale, freezeScale;
        private bool ownsClock;
        private double freezeUntil;
        private Coroutine freezeRoutine;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;
        private void OnEnable()
        {
            if (Instance != null && Instance != this) { enabled = false; return; }
            Instance = this;
        }
        private void CaptureClock()
        {
            if (ownsClock) return;
            baselineScale = Time.timeScale; baselineStep = Time.fixedDeltaTime; ownsClock = true;
        }
        private void ApplyClock()
        {
            if (!ownsClock) return;
            float scale = IsSlowed ? slowScale : baselineScale;
            if (IsHitStopped) scale = Mathf.Min(scale, freezeScale);
            Time.timeScale = scale;
            Time.fixedDeltaTime = baselineStep * scale / baselineScale;
            if (!IsSlowed && !IsHitStopped) ownsClock = false;
        }
        public bool Request(CombatMoment moment, float speed, float now)
        {
            if (!isActiveAndEnabled || settings == null || !settings.contextualSlowMotion || IsSlowed || now < cooldownUntil ||
                Time.timeScale <= 0 || (moment != CombatMoment.ChainExplosion && speed < settings.minimumSpeed)) return false;
            CaptureClock();
            slowScale = Mathf.Min(baselineScale, settings.slowScale);
            restoreAt = now + settings.realDuration; cooldownUntil = restoreAt + settings.realCooldown;
            IsSlowed = true; ApplyClock(); return true;
        }
        public void TriggerHitStop(float durationRealtime = 0.04f, float freezeTimeScale = 0.05f)
        {
            if (!isActiveAndEnabled || durationRealtime <= 0 || float.IsNaN(durationRealtime) || float.IsInfinity(durationRealtime) ||
                freezeTimeScale <= 0 || freezeTimeScale > 1 || float.IsNaN(freezeTimeScale) || Time.timeScale <= 0) return;
            CaptureClock();
            freezeScale = IsHitStopped ? Mathf.Min(freezeScale, freezeTimeScale) : freezeTimeScale;
            freezeUntil = System.Math.Max(IsHitStopped ? freezeUntil : 0, Time.realtimeSinceStartupAsDouble + durationRealtime);
            IsHitStopped = true; ApplyClock();
            if (freezeRoutine == null) freezeRoutine = StartCoroutine(ReleaseHitStop());
        }
        private IEnumerator ReleaseHitStop()
        {
            while (Time.realtimeSinceStartupAsDouble < freezeUntil)
                yield return new WaitForSecondsRealtime((float)(freezeUntil - Time.realtimeSinceStartupAsDouble));
            IsHitStopped = false; freezeRoutine = null;
            Tick(Time.unscaledTime); ApplyClock();
        }
        public static void Moment(CombatMoment moment, float speed)
        {
            if (Instance != null) Instance.Request(moment, speed, Time.unscaledTime);
        }
        public void Tick(float now)
        {
            if (IsSlowed && (settings == null || !settings.contextualSlowMotion || now >= restoreAt))
            { IsSlowed = false; ApplyClock(); }
        }
        private void Update() => Tick(Time.unscaledTime);
        public void Restore()
        {
            if (freezeRoutine != null) StopCoroutine(freezeRoutine);
            freezeRoutine = null; IsSlowed = false; IsHitStopped = false;
            ApplyClock();
        }
        private void OnDisable() { Restore(); if (Instance == this) Instance = null; }
        private void OnDestroy() => Restore();
    }
}
