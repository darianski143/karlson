using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jimmy.Combat
{
    // What a bullet hits, so the impact can wait until the visible bullet arrives.
    public readonly struct BulletImpact
    {
        public readonly Vector3 Point, Normal, Direction;
        public readonly Collider Collider;
        public BulletImpact(Vector3 point, Vector3 normal, Vector3 direction, Collider collider)
        { Point = point; Normal = normal; Direction = direction; Collider = collider; }
    }

    // One shared set of particle systems and pools for every shot; nothing is instantiated per bullet.
    // Runs late so the flash sits on the muzzle after recoil and sway have moved the weapon.
    [DefaultExecutionOrder(300)]
    public sealed class BulletEffects : MonoBehaviour
    {
        private sealed class Bullet
        {
            public LineRenderer line; public Vector3 start, direction; public float distance, head, length, speed, share;
            public bool active, impacted, hits; public BulletImpact impact;
        }
        private sealed class Hole
        {
            public Transform transform; public MeshRenderer renderer; public Collider surface;
            public Vector3 localPoint, localNormal; public float expires, roll; public bool scorch;
        }

        private BulletEffectsSettings s;
        private readonly List<Bullet> bullets = new List<Bullet>();
        private readonly List<Hole> holes = new List<Hole>();
        private int nextHole;
        private ParticleSystem flash, core, smoke, sparks, dust, glint;
        private Transform muzzleAnchor;
        private PhysicalWeapon muzzleWeapon;
        private Light flashLight;
        private float lightUntil, lightScale;
        private Mesh quad;
        private MaterialPropertyBlock block;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public int ActiveBullets { get { int n = 0; foreach (var b in bullets) if (b.active) n++; return n; } }
        public int ActiveHoles => ActiveDecals(false);
        public int ActiveScorches => ActiveDecals(true);
        private int ActiveDecals(bool scorch) { int n = 0; foreach (var h in holes) if (h.scorch == scorch && h.transform.gameObject.activeSelf) n++; return n; }
        // Null when the explosion materials have not been built; CombatEffects then falls back to the old sphere.
        public ExplosionEffects Explosions { get; private set; }

        public static BulletEffects Create(Transform parent, BulletEffectsSettings settings)
        {
            var effects = new GameObject("Bullet effects").AddComponent<BulletEffects>();
            effects.transform.SetParent(parent, false);
            effects.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            effects.Build(settings);
            return effects;
        }

        // ---------- public API ----------

        // share: 1 for a single bullet, less for shotgun pellets so eight of them do not make eight full impacts.
        public void Fire(Vector3 start, Vector3 end, BulletImpact? impact, bool enemy, float share)
        {
            Vector3 delta = end - start; float distance = delta.magnitude;
            if (distance < 0.01f) { if (impact.HasValue) Impact(impact.Value, share); return; }
            Bullet b = null;
            foreach (var candidate in bullets) if (!candidate.active) { b = candidate; break; }
            if (b == null) { b = new Bullet { line = CreateLine() }; bullets.Add(b); }
            b.start = start; b.direction = delta / distance; b.distance = distance; b.share = share;
            b.speed = Mathf.Max(s.bulletSpeed, distance / s.maxFlightTime);
            b.length = s.bulletLength * Mathf.Lerp(0.6f, 1f, share);
            b.head = Mathf.Min(distance, b.length * 0.75f);          // already out of the barrel on its first frame
            b.hits = impact.HasValue; b.impact = impact.GetValueOrDefault(); b.impacted = false; b.active = true;
            b.line.widthMultiplier = s.bulletWidth * Mathf.Lerp(0.6f, 1f, share);
            var color = enemy ? s.enemyBulletColor : s.bulletColor;
            block.SetColor(BaseColor, color); b.line.SetPropertyBlock(block);
            b.line.enabled = true; Draw(b);
        }

        public void Muzzle(PhysicalWeapon weapon, float size, float smokeAmount)
        {
            if (weapon == null) return;
            muzzleWeapon = weapon; FollowMuzzle();
            float scale = s.flashSize * size;
            if (scale > 0f)
            {
                for (int i = 0; i < 2; i++) Emit(flash, Vector3.forward * (0.12f * scale), Vector3.zero, scale * Random.Range(0.8f, 1.25f), s.flashDuration, s.flashColor);
                // A few glowing puffs pushed forward read as a cone of burning gas from the side.
                for (int i = 0; i < 4; i++)
                    Emit(core, Vector3.forward * (scale * 0.2f * i), Vector3.forward * (scale * 6f), scale * (0.6f - 0.11f * i), s.flashDuration * 0.9f, s.flashColor);
                lightUntil = Time.time + s.flashDuration; lightScale = size;
            }
            int puffs = Mathf.RoundToInt(s.muzzleSmoke * smokeAmount);
            Vector3 forward = muzzleAnchor.forward;
            for (int i = 0; i < puffs; i++)
                Emit(smoke, muzzleAnchor.position + forward * (0.04f * i), forward * Random.Range(0.5f, 1.8f) + Vector3.up * 0.25f + Random.insideUnitSphere * 0.2f,
                    Random.Range(0.05f, 0.1f) * Mathf.Sqrt(Mathf.Max(0.1f, size)), Random.Range(0.35f, 0.8f), new Color(0.6f, 0.6f, 0.62f, 0.3f));
        }

        public void Impact(BulletImpact hit, float share = 1f)
        {
            Vector3 normal = hit.Normal.sqrMagnitude > 0.01f ? hit.Normal.normalized : Vector3.up;
            Vector3 bounce = hit.Direction.sqrMagnitude > 0.01f ? Vector3.Reflect(hit.Direction.normalized, normal) : normal;
            Vector3 axis = (normal * 1.2f + bounce).normalized, origin = hit.Point + normal * 0.02f;
            bool living = hit.Collider != null && CombatQueries.Find<CombatHealth>(hit.Collider) != null;
            Emit(glint, origin, Vector3.zero, Mathf.Lerp(0.12f, 0.3f, share), 0.06f, s.sparkColor);
            int count = Mathf.CeilToInt(s.sparks * share);
            for (int i = 0; i < count; i++)
                Emit(sparks, origin, (axis + Random.insideUnitSphere * 0.75f) * (s.sparkSpeed * Random.Range(0.35f, 1.25f)),
                    Random.Range(0.008f, 0.018f), Random.Range(0.12f, 0.42f), s.sparkColor);
            if (living) return;                                        // no plaster dust or holes on enemies
            int puffs = Mathf.CeilToInt(s.dust * share);
            for (int i = 0; i < puffs; i++)
                Emit(dust, origin, (normal * Random.Range(0.5f, 1.6f) + Random.insideUnitSphere * 0.5f),
                    s.dustSize * Random.Range(0.5f, 1f) * Mathf.Lerp(0.7f, 1f, share), Random.Range(0.35f, 0.8f), s.dustColor);
            if (hit.Collider != null) AddHole(hit.Collider, hit.Point, normal, share);
        }

        // ---------- bullets ----------

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            foreach (var b in bullets)
            {
                if (!b.active) continue;
                b.head += b.speed * dt;
                if (!b.impacted && b.head >= b.distance) { b.impacted = true; if (b.hits) Impact(b.impact, b.share); }
                if (b.head - b.length >= b.distance) { b.active = false; b.line.enabled = false; continue; }
                Draw(b);
            }
            FollowMuzzle();
            float left = (lightUntil - Time.time) / Mathf.Max(0.001f, s.flashDuration);
            flashLight.enabled = left > 0f && s.flashLight > 0f;
            if (flashLight.enabled) flashLight.intensity = s.flashLight * lightScale * left;
            UpdateHoles();
        }

        private static void Draw(Bullet b)
        {
            b.line.SetPosition(0, b.start + b.direction * Mathf.Clamp(b.head - b.length, 0f, b.distance));
            b.line.SetPosition(1, b.start + b.direction * Mathf.Min(b.head, b.distance));
        }

        private void FollowMuzzle()
        {
            if (muzzleWeapon == null || !muzzleWeapon.IsOwned) return;
            var t = muzzleWeapon.transform;
            muzzleAnchor.SetPositionAndRotation(t.TransformPoint(muzzleWeapon.MuzzleLocalPoint), t.rotation);
        }

        // ---------- bullet holes ----------

        private void AddHole(Collider surface, Vector3 point, Vector3 normal, float share)
        {
            if (s.maximumHoles <= 0 || s.hole == null || s.holeSize <= 0f) return;
            AddDecal(surface, point, normal, s.holeSize * Random.Range(0.8f, 1.2f) * Mathf.Lerp(0.65f, 1f, share), s.hole, s.holeLifetime);
        }

        internal void AddDecal(Collider surface, Vector3 point, Vector3 normal, float size, Material material, float lifetime)
        {
            if (material == null || size <= 0f || s.maximumHoles <= 0) return;
            var body = surface.attachedRigidbody;
            if (body != null && !body.isKinematic) return;             // loose props and thrown weapons stay clean
            Hole h;
            if (holes.Count < s.maximumHoles)
            {
                var go = new GameObject("Bullet hole"); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                h = new Hole { transform = go.transform, renderer = go.AddComponent<MeshRenderer>() };
                h.renderer.shadowCastingMode = ShadowCastingMode.Off;
                holes.Add(h);
            }
            else { h = holes[nextHole % holes.Count]; nextHole++; }
            h.scorch = material == s.scorch; h.renderer.sharedMaterial = material;
            h.renderer.sortingOrder = h.scorch ? -2 : -1;             // decals under smoke and fire, holes over scorch marks
            h.surface = surface; h.roll = Random.Range(0f, 360f); h.expires = Time.time + lifetime;
            h.localPoint = surface.transform.InverseTransformPoint(point + normal * (h.scorch ? 0.005f : 0.007f));
            h.localNormal = surface.transform.InverseTransformDirection(normal);
            h.transform.localScale = Vector3.one * size;
            h.transform.gameObject.SetActive(true);
            Place(h);
        }

        // Holes follow doors and vanish with broken glass, without being parented to (possibly stretched) scene objects.
        private void UpdateHoles()
        {
            foreach (var h in holes)
            {
                if (!h.transform.gameObject.activeSelf) continue;
                float left = h.expires - Time.time;
                if (left <= 0f || h.surface == null || !h.surface.enabled || !h.surface.gameObject.activeInHierarchy)
                { h.transform.gameObject.SetActive(false); h.surface = null; continue; }
                if (h.surface.transform.hasChanged || left < 1f) Place(h);
                block.SetColor(BaseColor, new Color(1f, 1f, 1f, Mathf.Clamp01(left)));
                h.renderer.SetPropertyBlock(block);
            }
        }

        private static void Place(Hole h)
        {
            var t = h.surface.transform;
            Vector3 normal = t.TransformDirection(h.localNormal);
            h.transform.SetPositionAndRotation(t.TransformPoint(h.localPoint), Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, h.roll));
        }

        // ---------- setup ----------

        private void Build(BulletEffectsSettings settings)
        {
            s = settings; block = new MaterialPropertyBlock();
            muzzleAnchor = new GameObject("Muzzle").transform; muzzleAnchor.SetParent(transform, false);
            flash = NewSystem("Flash", s.flash, muzzleAnchor, ParticleSystemSimulationSpace.Local, 16);
            core = NewSystem("Flash core", s.glow, muzzleAnchor, ParticleSystemSimulationSpace.Local, 32);
            smoke = NewSystem("Smoke", s.smoke, transform, ParticleSystemSimulationSpace.World, 128);
            sparks = NewSystem("Sparks", s.glow, transform, ParticleSystemSimulationSpace.World, 600);
            dust = NewSystem("Dust", s.smoke, transform, ParticleSystemSimulationSpace.World, 200);
            glint = NewSystem("Glint", s.glow, transform, ParticleSystemSimulationSpace.World, 64);
            Fade(flash, 1f, 0.6f); Grow(flash, 0.7f, 1.2f);
            Fade(core, 1f, 0f);
            Fade(smoke, 1f, 0f); Grow(smoke, 0.7f, 3.5f); Drag(smoke, 2.5f);
            Fade(dust, 1f, 0f); Grow(dust, 0.45f, 1.6f); Drag(dust, 3f);
            Fade(glint, 1f, 0f); Fade(sparks, 1f, 0f); Drag(sparks, 0.8f);
            var main = sparks.main; main.gravityModifier = 1.2f;
            var look = sparks.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch; look.velocityScale = 0.035f; look.lengthScale = 1.5f;
            var dustMain = dust.main; dustMain.gravityModifier = 0.05f;

            flashLight = muzzleAnchor.gameObject.AddComponent<Light>();
            flashLight.type = LightType.Point; flashLight.range = 6f; flashLight.color = new Color(1f, 0.65f, 0.3f);
            flashLight.shadows = LightShadows.None; flashLight.enabled = false;

            if (s.fire != null && s.debris != null && s.ring != null)
            {
                Explosions = new GameObject("Explosions").AddComponent<ExplosionEffects>();
                Explosions.transform.SetParent(transform, false); Explosions.Build(s, this);
            }

            quad = new Mesh { name = "Bullet hole quad", hideFlags = HideFlags.DontSave };
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
            quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        }

        private void OnDestroy() { if (quad != null) Destroy(quad); }

        private LineRenderer CreateLine()
        {
            var go = new GameObject("Bullet"); go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2; line.useWorldSpace = true; line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View; line.sharedMaterial = s.streak;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1f));
            return line;
        }

        internal static ParticleSystem NewSystem(string name, Material material, Transform parent, ParticleSystemSimulationSpace space, int capacity)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true; main.playOnAwake = false; main.maxParticles = capacity; main.simulationSpace = space;
            main.startSpeed = 0f; main.scalingMode = ParticleSystemScalingMode.Shape;
            var emission = system.emission; emission.enabled = false;  // only explicit Emit calls
            var shape = system.shape; shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.maxParticleSize = 2f;
            system.Play();
            return system;
        }

        internal static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
        {
            // Particle colours are 8-bit: keep the hue in the particle and the HDR brightness in the material.
            float peak = Mathf.Max(1f, color.maxColorComponent);
            system.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startLifetime = lifetime, rotation = Random.Range(0f, 360f),
                startColor = new Color(color.r / peak, color.g / peak, color.b / peak, color.a),
            }, 1);
        }

        internal static void Fade(ParticleSystem system, float from, float to)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(from, 0f), new GradientAlphaKey(Mathf.Lerp(from, to, 0.35f), 0.5f), new GradientAlphaKey(to, 1f) });
            var module = system.colorOverLifetime; module.enabled = true; module.color = gradient;
        }

        internal static void Grow(ParticleSystem system, float from, float to)
        {
            var module = system.sizeOverLifetime; module.enabled = true;
            module.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, from, 1f, to));
        }

        internal static void Drag(ParticleSystem system, float drag)
        {
            var module = system.limitVelocityOverLifetime; module.enabled = true;
            module.limit = 1000f; module.dampen = 0f; module.drag = drag;
            module.multiplyDragByParticleSize = false; module.multiplyDragByParticleVelocity = false;
        }
    }
}
