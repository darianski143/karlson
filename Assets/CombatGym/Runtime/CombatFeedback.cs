using Jimmy.Movement;
using UnityEngine;
namespace Jimmy.Combat
{
    [DefaultExecutionOrder(100)]
    public sealed class CombatFeedback : MonoBehaviour
    {
        public CombatTuning settings;
        public Camera playerCamera;
        public GameObject muzzleFlash;
        private float kick, flashUntil, hitUntil, emptyUntil;
        private AudioSource emptySource;
        private AudioClip generatedClick;
        private float shakeStrength, shakeUntil, shakeDuration;
        private Quaternion appliedRotation = Quaternion.identity, lastRotation;
        private Vector3 appliedPosition, lastPosition;
        private bool hasOffset;
        public float ActiveShake => Time.unscaledTime < shakeUntil ? shakeStrength : 0;
        public void TriggerShake(float intensity, float duration)
        {
            if (settings == null || !isActiveAndEnabled || intensity <= 0 || duration <= 0 ||
                float.IsNaN(intensity) || float.IsInfinity(intensity) || float.IsNaN(duration) || float.IsInfinity(duration)) return;
            shakeStrength = Mathf.Min(settings.maximumShake, Mathf.Max(ActiveShake, intensity));
            shakeUntil = Mathf.Max(shakeUntil, Time.unscaledTime + duration);
            shakeDuration = Mathf.Max(0.001f, shakeUntil - Time.unscaledTime);
        }
        public void RemoveCameraOffset()
        {
            if (!hasOffset || playerCamera == null) { hasOffset = false; return; }
            var camera = playerCamera.transform;
            // A view controller may already have replaced either component of the base pose.
            if (Quaternion.Angle(camera.localRotation, lastRotation) < 0.001f)
                camera.localRotation *= Quaternion.Inverse(appliedRotation);
            if ((camera.localPosition - lastPosition).sqrMagnitude < 0.00000001f)
                camera.localPosition -= appliedPosition;
            hasOffset = false;
        }
        private void Update() => RemoveCameraOffset();
        public void Chambered(WeaponDefinition definition)
        {
            if (!Application.isPlaying || definition.chamberVolume <= 0) return;
            EnsureClick();
            emptySource.PlayOneShot(definition.chamberClip != null ? definition.chamberClip : generatedClick, definition.chamberVolume);
        }
        private void EnsureClick()
        {
            if (emptySource == null) { emptySource = gameObject.AddComponent<AudioSource>(); emptySource.playOnAwake = false; emptySource.spatialBlend = 0; }
            if (generatedClick != null) return;
            var samples = new float[882];
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(i * 1.7f) * Mathf.Exp(-i / 90f);
            generatedClick = AudioClip.Create("Weapon mechanism", samples.Length, 1, 44100, false);
            generatedClick.SetData(samples, 0);
        }
        public void Empty()
        {
            if (settings == null) return;
            emptyUntil = Time.unscaledTime + settings.emptyFeedbackDuration;
            if (!Application.isPlaying || settings.emptyClickVolume <= 0) return;
            if (emptySource == null) { emptySource = gameObject.AddComponent<AudioSource>(); emptySource.playOnAwake = false; emptySource.spatialBlend = 0; }
            var clip = settings.emptyClick;
            if (clip == null)
            {
                if (generatedClick == null)
                {
                    var samples = new float[882];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = Mathf.Sin(i * 1.7f) * Mathf.Exp(-i / 90f);
                    generatedClick = AudioClip.Create("Empty weapon click", samples.Length, 1, 44100, false);
                    generatedClick.SetData(samples, 0);
                }
                clip = generatedClick;
            }
            emptySource.PlayOneShot(clip, settings.emptyClickVolume);
        }
        private void OnDestroy() { if (generatedClick != null) Destroy(generatedClick); }
        public void Fired(float amount)
        {
            if (settings == null) return;
            kick = Mathf.Min(settings.maximumViewKick, kick + amount);
            flashUntil = Time.unscaledTime + settings.muzzleDuration;
            TriggerShake(settings.shotShake, settings.shotShakeDuration);
        }
        public void Hit() { if (settings != null) hitUntil = Time.unscaledTime + settings.hitConfirmDuration; }
        private void LateUpdate()
        {
            if (settings == null || playerCamera == null) return;
            kick = Mathf.Lerp(kick, 0, 1 - Mathf.Exp(-settings.cameraRecovery * Time.unscaledDeltaTime));
            RemoveCameraOffset();
            float envelope = Mathf.Clamp01((shakeUntil - Time.unscaledTime) / Mathf.Max(0.001f, shakeDuration));
            float strength = ActiveShake * envelope * settings.cameraIntensity;
            float phase = Time.unscaledTime * settings.shakeFrequency;
            var wave = new Vector3(Mathf.Sin(phase * 1.13f), Mathf.Sin(phase * 1.71f + 1), Mathf.Cos(phase * 1.37f));
            appliedRotation = Quaternion.Euler(wave * (settings.shakeDegrees * strength) + Vector3.left * kick * settings.cameraIntensity);
            appliedPosition = wave * (settings.shakePosition * strength);
            playerCamera.transform.localRotation *= appliedRotation;
            playerCamera.transform.localPosition += appliedPosition;
            lastRotation = playerCamera.transform.localRotation; lastPosition = playerCamera.transform.localPosition;
            hasOffset = true;
            // The particle muzzle flash (BulletEffects) replaces the old sphere.
            bool particles = CombatEffects.Instance != null && CombatEffects.Instance.Bullets != null;
            if (muzzleFlash != null) muzzleFlash.SetActive(!particles && Time.unscaledTime < flashUntil);
        }
        private void OnDisable() { RemoveCameraOffset(); kick = shakeStrength = shakeUntil = 0; if (muzzleFlash != null) muzzleFlash.SetActive(false); }
        // Rebuilt at 10 Hz instead of on every OnGUI call (string formatting there was a steady GC source).
        private string telemetryText = "";
        private float nextTelemetryRefresh;
        private PlayerCombat telemetryCombat;
        private CombatHealth telemetryHealth;
        private void RefreshTelemetry()
        {
            nextTelemetryRefresh = Time.unscaledTime + 0.1f;
            if (telemetryCombat == null) telemetryCombat = GetComponent<PlayerCombat>();
            if (telemetryHealth == null) telemetryHealth = GetComponent<CombatHealth>();
            var combat = telemetryCombat; var health = telemetryHealth;
            telemetryText =
                $"{combat?.Equipped?.displayName} | HP {health?.Health:F0} | Shots {combat?.ShotsFired} | Hits {combat?.LastPelletHits}\n" +
                $"Time {Time.timeScale:F2} | Fixed step {Time.fixedDeltaTime:F4}s | Ammo {combat?.EquippedAmmo} | Flip {combat?.IsReloading}\n" +
                "LMB / X: fire | 1 / 2 / 3 / 4 or Next / Previous: equip | E: pickup | R: flip reload | G: throw";
        }
        private void OnGUI()
        {
            if (settings == null) return;
            float x = Screen.width / 2f, y = Screen.height / 2f;
            GUI.color = Time.unscaledTime < hitUntil ? Color.yellow : Color.white;
            GUI.Label(new Rect(x - 5, y - 10, 20, 20), Time.unscaledTime < hitUntil ? "×" : "+");
            GUI.color = Color.white;
            if (Time.unscaledTime < emptyUntil) GUI.Label(new Rect(x - 120, y + 24, 280, 24), "EMPTY — FLIP [R] / THROW [G]");
            if (!settings.telemetry) return;
            if (Time.unscaledTime >= nextTelemetryRefresh) RefreshTelemetry();
            GUI.Box(new Rect(16, Screen.height - 98, 520, 82), "COMBAT LAB / 03");
            GUI.Label(new Rect(30, Screen.height - 76, 490, 64), telemetryText);
        }
    }
}
