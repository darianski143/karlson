using UnityEngine;
namespace Jimmy.Combat
{
    // Pure view of CombatEnemy's windup.
    //  Ranged: yellow tracking beam -> red as it charges -> pulsing hot beam while the aim is locked.
    //  Melee:  no beam; the body glows red as it charges, a short arc on the floor marks the swing reach, white flash on release.
    [DisallowMultipleComponent]
    public sealed class EnemyTelegraph : MonoBehaviour
    {
        public LineRenderer beam;
        [Tooltip("Optional charging sphere at the eye. Created at runtime when empty and createChargeOrb is set.")]
        public Transform chargeOrb;
        public bool createChargeOrb = true;
        [Tooltip("Optional eye/weapon renderer that flashes with the telegraph colour.")]
        public Renderer flashRenderer;
        public Color trackingColor = new Color(1, 0.85f, 0.1f, 1);
        public Color chargedColor = new Color(1, 0.08f, 0.03f, 1);
        public Color lockedColor = new Color(1, 0.95f, 0.9f, 1);
        [Tooltip("0 = keep the beam's authored width.")]
        [Min(0)] public float trackingWidth;
        [Min(1)] public float lockedWidthScale = 2.5f;
        [Min(0)] public float orbMaxScale = 0.35f;
        [Min(0)] public float lockPulseFrequency = 30;
        [Header("Melee")]
        public Color meleeGlowColor = new Color(1, 0.05f, 0.02f, 1);
        public Color meleeStrikeColor = Color.white;
        [Min(0)] public float meleeStrikeFlash = 0.12f;
        [Range(4, 48)] public int meleeArcSegments = 16;
        [Min(0.001f)] public float meleeArcWidth = 0.06f;

        public bool Visible { get; private set; }
        public bool Locked { get; private set; }
        public Color CurrentColor { get; private set; }

        private MaterialPropertyBlock block;
        private Renderer orbRenderer;
        private LineRenderer meleeArc;
        private Renderer[] bodyRenderers;
        private Color[] bodyColors;
        private bool bodyTinted;
        private float strikeUntil = float.NegativeInfinity;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public void Show(Vector3 origin, Vector3 aim, float charge, bool locked, float now)
        {
            charge = Mathf.Clamp01(charge);
            float pulse = 0.5f + 0.5f * Mathf.Sin(now * lockPulseFrequency);
            CurrentColor = locked ? Color.Lerp(chargedColor, lockedColor, pulse) : Color.Lerp(trackingColor, chargedColor, charge * charge);
            Visible = true; Locked = locked;
            if (beam != null)
            {
                if (trackingWidth <= 0) trackingWidth = Mathf.Max(0.005f, beam.startWidth);
                beam.enabled = true; beam.positionCount = 2;
                beam.SetPosition(0, origin); beam.SetPosition(1, aim);
                beam.startWidth = beam.endWidth = locked ? trackingWidth * lockedWidthScale : Mathf.Lerp(trackingWidth, trackingWidth * 1.6f, charge);
                beam.startColor = beam.endColor = CurrentColor;
                Tint(beam, CurrentColor);
            }
            EnsureOrb(origin);
            if (chargeOrb != null)
            {
                chargeOrb.gameObject.SetActive(true); chargeOrb.position = origin;
                chargeOrb.localScale = Vector3.one * orbMaxScale * (locked ? 1 + 0.3f * pulse : Mathf.Max(0.05f, charge));
                if (orbRenderer != null) Tint(orbRenderer, CurrentColor);
            }
            if (flashRenderer != null) Tint(flashRenderer, CurrentColor * (locked ? 2 : 1));
        }

        public void Hide()
        {
            Visible = Locked = false;
            if (beam != null) beam.enabled = false;
            if (chargeOrb != null) chargeOrb.gameObject.SetActive(false);
            if (flashRenderer != null) flashRenderer.SetPropertyBlock(null);
            if (Time.time >= strikeUntil || !Application.isPlaying) { HideMeleeArc(); RestoreBody(); }
        }

        // ---------- Melee ----------
        // center = enemy root, forward = swing direction, reach = melee range (from the eye, drawn on the floor).
        public void ShowMelee(Vector3 center, Vector3 forward, float reach, float arcDegrees, float charge, bool locked, float now)
        {
            charge = Mathf.Clamp01(charge);
            float pulse = 0.5f + 0.5f * Mathf.Sin(now * lockPulseFrequency);
            Visible = true; Locked = locked;
            if (beam != null) beam.enabled = false;               // never a long laser for melee
            if (chargeOrb != null) chargeOrb.gameObject.SetActive(false);
            // Body heats up while charging, throbs once the swing is committed.
            float glow = locked ? 0.75f + 0.25f * pulse : charge * 0.8f;
            CurrentColor = Color.Lerp(trackingColor, meleeGlowColor, locked ? 1 : charge);
            TintBody(meleeGlowColor, glow);
            DrawMeleeArc(center, forward, reach, arcDegrees, CurrentColor, locked ? 1.5f : 1);
        }

        // Release frame: white flash on body and arc, faded out by Update.
        public void MeleeStrike(Vector3 center, Vector3 forward, float reach, float arcDegrees, float now)
        {
            Visible = Locked = false;
            if (beam != null) beam.enabled = false;
            strikeUntil = now + meleeStrikeFlash;
            CurrentColor = meleeStrikeColor;
            TintBody(meleeStrikeColor, 1);
            DrawMeleeArc(center, forward, reach, arcDegrees, meleeStrikeColor, 2.5f);
        }

        private void Update()
        {
            if (Visible || float.IsNegativeInfinity(strikeUntil)) return;
            if (Time.time < strikeUntil)
            {
                float k = (strikeUntil - Time.time) / Mathf.Max(0.001f, meleeStrikeFlash);
                TintBody(meleeStrikeColor, k);
                if (meleeArc != null) meleeArc.startColor = meleeArc.endColor = new Color(1, 1, 1, k);
                return;
            }
            strikeUntil = float.NegativeInfinity; HideMeleeArc(); RestoreBody();
        }

        private void DrawMeleeArc(Vector3 center, Vector3 forward, float reach, float arcDegrees, Color color, float widthScale)
        {
            if (!EnsureMeleeArc()) return;
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f) flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            flat.Normalize();
            float floor = FloorHeight(center);
            Vector3 origin = new Vector3(center.x, floor + 0.05f, center.z);
            int count = Mathf.Max(2, meleeArcSegments + 1);
            meleeArc.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                float angle = -arcDegrees * 0.5f + arcDegrees * i / (count - 1);
                meleeArc.SetPosition(i, origin + Quaternion.AngleAxis(angle, Vector3.up) * flat * reach);
            }
            meleeArc.startWidth = meleeArc.endWidth = meleeArcWidth * widthScale;
            meleeArc.startColor = meleeArc.endColor = color;
            Tint(meleeArc, color);
            meleeArc.enabled = true;
        }

        private bool EnsureMeleeArc()
        {
            if (meleeArc != null) return true;
            if (!Application.isPlaying) return false;
            var obj = new GameObject("Melee reach arc"); obj.transform.SetParent(transform, false);
            meleeArc = obj.AddComponent<LineRenderer>();
            meleeArc.useWorldSpace = true; meleeArc.loop = false; meleeArc.numCapVertices = 2;
            meleeArc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (beam != null) meleeArc.sharedMaterial = beam.sharedMaterial;
            return true;
        }
        private void HideMeleeArc() { if (meleeArc != null) meleeArc.enabled = false; }

        private float FloorHeight(Vector3 center)
        {
            foreach (var hit in Physics.RaycastAll(center + Vector3.up * 0.1f, Vector3.down, 4, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(transform)) return hit.point.y;
            return center.y - 1; // capsule pivot is its centre
        }

        // Body glow: tints the enemy's own mesh renderers (not the telegraph lines/orb) towards a colour.
        private void TintBody(Color color, float amount)
        {
            if (bodyRenderers == null)
            {
                var list = new System.Collections.Generic.List<Renderer>();
                foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                    if (!(renderer is LineRenderer) && renderer != orbRenderer && renderer.sharedMaterial != null) list.Add(renderer);
                bodyRenderers = list.ToArray(); bodyColors = new Color[bodyRenderers.Length];
                for (int i = 0; i < bodyRenderers.Length; i++)
                {
                    var material = bodyRenderers[i].sharedMaterial;
                    bodyColors[i] = material.HasProperty(BaseColor) ? material.GetColor(BaseColor) :
                        material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
                }
            }
            amount = Mathf.Clamp01(amount);
            for (int i = 0; i < bodyRenderers.Length; i++)
                if (bodyRenderers[i] != null) Tint(bodyRenderers[i], Color.Lerp(bodyColors[i], color, amount));
            bodyTinted = true;
        }
        private void RestoreBody()
        {
            if (!bodyTinted || bodyRenderers == null) return;
            foreach (var renderer in bodyRenderers) if (renderer != null) renderer.SetPropertyBlock(null);
            bodyTinted = false;
        }

        private void EnsureOrb(Vector3 origin)
        {
            if (chargeOrb != null) { if (orbRenderer == null) orbRenderer = chargeOrb.GetComponent<Renderer>(); return; }
            if (!createChargeOrb || !Application.isPlaying) return;
            var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere); obj.name = "Telegraph charge";
            Destroy(obj.GetComponent<Collider>());
            obj.transform.SetParent(transform, false); obj.transform.position = origin;
            orbRenderer = obj.GetComponent<Renderer>();
            orbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (beam != null && beam.sharedMaterial != null) orbRenderer.sharedMaterial = beam.sharedMaterial;
            chargeOrb = obj.transform;
        }

        private void Tint(Renderer target, Color color)
        {
            block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(block);
            block.SetColor(BaseColor, color); block.SetColor(ColorId, color); block.SetColor(Emission, color);
            target.SetPropertyBlock(block);
        }

        private void OnDisable() { strikeUntil = float.NegativeInfinity; Hide(); }
    }
}
