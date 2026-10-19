using UnityEngine;
namespace Jimmy.Combat
{
    // Where an encounter enemy appears. Place the transform on the floor; forward is the initial facing
    // when the player is not known. Telegraph: a closing floor ring + growing energy orb + light pillar,
    // then a short burst when the enemy materialises. The enemy itself is only instantiated at the burst,
    // so its Rigidbody / NavMeshAgent never exist during the warning.
    public sealed class EncounterSpawnPoint : MonoBehaviour
    {
        public Material telegraphMaterial;
        public Color color = new Color(1, 0.25f, 0.08f, 1);
        public Color burstColor = new Color(1, 0.95f, 0.85f, 1);
        [Min(0.1f)] public float ringRadius = 1.1f;
        [Min(0)] public float pillarHeight = 2.4f;
        [Min(0.05f)] public float orbSize = 0.8f;
        [Min(0)] public float burstDuration = 0.15f;

        public bool IsTelegraphing => phase == Phase.Charging;
        public int TelegraphCount { get; private set; }

        private enum Phase { None, Charging, Burst }
        private Phase phase;
        private float started, duration, burstUntil;
        private LineRenderer ring, pillar;
        private Transform orb;
        private Renderer orbRenderer;
        private MaterialPropertyBlock block;
        private static Material fallback;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private const int RingPoints = 40;

        public void BeginTelegraph(float seconds)
        {
            TelegraphCount++;
            phase = Phase.Charging; started = Time.time; duration = Mathf.Max(0.01f, seconds);
            if (!Application.isPlaying) return; // logic only in edit-mode tests
            EnsureVisuals();
            SetVisible(true);
            Animate(0);
        }

        // Called by the director in the frame the enemy is instantiated.
        public void Burst()
        {
            phase = Phase.Burst; burstUntil = Time.time + burstDuration;
            if (!Application.isPlaying || orb == null) { phase = Phase.None; return; }
            pillar.enabled = false;
            orb.localScale = Vector3.one * orbSize * 2.2f;
            Paint(orbRenderer, burstColor); Paint(ring, burstColor);
        }

        private void Update()
        {
            if (phase == Phase.Charging) Animate(Mathf.Clamp01((Time.time - started) / duration));
            else if (phase == Phase.Burst)
            {
                float k = Mathf.Clamp01((burstUntil - Time.time) / Mathf.Max(0.001f, burstDuration));
                if (orb != null) orb.localScale = Vector3.one * orbSize * 2.2f * k;
                if (k <= 0) { phase = Phase.None; SetVisible(false); }
            }
        }

        private void Animate(float t)
        {
            if (ring == null) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 30);
            Color current = Color.Lerp(color, burstColor, t * t * pulse);
            float radius = ringRadius * Mathf.Lerp(1.4f, 0.45f, t); // closes in on the spawn spot
            Vector3 center = transform.position + Vector3.up * 0.05f;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2 / RingPoints;
                ring.SetPosition(i, center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius);
            }
            ring.startWidth = ring.endWidth = Mathf.Lerp(0.04f, 0.1f, t);
            pillar.SetPosition(0, center); pillar.SetPosition(1, center + Vector3.up * pillarHeight * t);
            pillar.startWidth = pillar.endWidth = Mathf.Lerp(0.02f, 0.12f, t);
            orb.position = transform.position + Vector3.up * 1f;
            orb.localScale = Vector3.one * orbSize * Mathf.Max(0.05f, t);
            Paint(ring, current); Paint(pillar, current); Paint(orbRenderer, current);
        }

        private void EnsureVisuals()
        {
            if (ring != null) return;
            var material = telegraphMaterial != null ? telegraphMaterial : Fallback();
            ring = Line("Spawn ring", material, RingPoints, true);
            pillar = Line("Spawn pillar", material, 2, false);
            var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere); obj.name = "Spawn orb";
            Destroy(obj.GetComponent<Collider>());
            obj.transform.SetParent(transform, false);
            orbRenderer = obj.GetComponent<Renderer>(); orbRenderer.sharedMaterial = material;
            orbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            orb = obj.transform;
        }

        private LineRenderer Line(string name, Material material, int points, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = true; line.loop = loop; line.positionCount = points;
            line.sharedMaterial = material; line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        private void SetVisible(bool visible)
        {
            if (ring != null) ring.enabled = visible;
            if (pillar != null) pillar.enabled = visible;
            if (orb != null) orb.gameObject.SetActive(visible);
        }

        private void Paint(Renderer target, Color value)
        {
            if (target == null) return;
            if (target is LineRenderer line) line.startColor = line.endColor = value;
            block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(block); block.SetColor(BaseColor, value); block.SetColor(ColorId, value);
            target.SetPropertyBlock(block);
        }

        // Used only when no material is assigned (the encounter builder assigns the project's Warning red).
        private static Material Fallback()
        {
            if (fallback == null) { var shader = Shader.Find("Sprites/Default"); if (shader != null) fallback = new Material(shader); }
            return fallback;
        }

        private void OnDisable() { phase = Phase.None; SetVisible(false); }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(color.r, color.g, color.b, 0.9f);
            Vector3 p = transform.position + Vector3.up * 0.05f;
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2 / 16, b = (i + 1) * Mathf.PI * 2 / 16;
                Gizmos.DrawLine(p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * ringRadius, p + new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * ringRadius);
            }
            Gizmos.DrawLine(p, p + transform.forward * ringRadius * 1.5f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up, 0.25f);
        }
    }
}
