using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jimmy.Combat
{
    // Layered explosion: white-hot flash, fireball, black smoke, embers, debris, ground shock ring and a scorch mark.
    // Shared particle systems, like BulletEffects; visual only, damage lives in ExplosionService.
    public sealed class ExplosionEffects : MonoBehaviour
    {
        private const int LightCount = 4;
        private BulletEffectsSettings s;
        private BulletEffects bullets;
        private ParticleSystem flash, fire, smoke, embers, debris, ring, dust;
        private readonly List<Light> lights = new List<Light>();
        private readonly float[] lightStart = new float[LightCount], lightPower = new float[LightCount];
        private int nextLight;

        public int Explosions { get; private set; }

        internal void Build(BulletEffectsSettings settings, BulletEffects owner)
        {
            s = settings; bullets = owner;
            var world = ParticleSystemSimulationSpace.World;
            flash = BulletEffects.NewSystem("Explosion flash", s.glow, transform, world, 32);
            fire = BulletEffects.NewSystem("Fireball", s.fire, transform, world, 300);
            smoke = BulletEffects.NewSystem("Explosion smoke", s.smoke, transform, world, 300);
            embers = BulletEffects.NewSystem("Embers", s.glow, transform, world, 800);
            debris = BulletEffects.NewSystem("Debris", s.debris, transform, world, 160);
            ring = BulletEffects.NewSystem("Shock ring", s.ring, transform, world, 16);
            dust = BulletEffects.NewSystem("Ground dust", s.smoke, transform, world, 300);

            BulletEffects.Fade(flash, 1f, 0f);
            // Fire cools from yellow through orange to soot before it disappears.
            Colors(fire, new[] { new Color(1f, 0.82f, 0.45f), new Color(1f, 0.42f, 0.1f), new Color(0.5f, 0.13f, 0.03f), new Color(0.06f, 0.05f, 0.05f) },
                new[] { 0f, 0.25f, 0.55f, 0.9f }, new[] { 0.9f, 1f, 0.85f, 0f });
            BulletEffects.Grow(fire, 0.45f, 1.25f); BulletEffects.Drag(fire, 4.5f); Spin(fire, 1.2f);
            Colors(smoke, new[] { Color.white, Color.white, Color.white, Color.white }, new[] { 0f, 0.15f, 0.5f, 1f }, new[] { 0f, 1f, 0.7f, 0f });
            BulletEffects.Grow(smoke, 0.5f, 1.5f); BulletEffects.Drag(smoke, 2.2f); Spin(smoke, 0.5f);
            var smokeMain = smoke.main; smokeMain.gravityModifier = -0.07f;
            BulletEffects.Fade(embers, 1f, 0f); BulletEffects.Drag(embers, 1.4f);
            var emberMain = embers.main; emberMain.gravityModifier = 0.9f;
            var look = embers.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch; look.velocityScale = 0.04f; look.lengthScale = 1.5f;
            BulletEffects.Fade(ring, 0.9f, 0f); BulletEffects.Grow(ring, 0.1f, 1f);
            ring.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            BulletEffects.Fade(dust, 1f, 0f); BulletEffects.Grow(dust, 0.4f, 1.4f); BulletEffects.Drag(dust, 3.2f); Spin(dust, 0.6f);

            var chunks = debris.GetComponent<ParticleSystemRenderer>();
            chunks.renderMode = ParticleSystemRenderMode.Mesh; chunks.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            chunks.alignment = ParticleSystemRenderSpace.World; chunks.shadowCastingMode = ShadowCastingMode.On; chunks.receiveShadows = true;
            var debrisMain = debris.main; debrisMain.gravityModifier = 2f; debrisMain.startRotation3D = true;
            Spin(debris, 9f);
            var shrink = debris.sizeOverLifetime; shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));
            var collision = debris.collision; collision.enabled = true; collision.type = ParticleSystemCollisionType.World;
            collision.bounce = 0.35f; collision.dampen = 0.35f; collision.lifetimeLoss = 0f; collision.radiusScale = 0.5f;
            collision.quality = ParticleSystemCollisionQuality.Medium;

            for (int i = 0; i < LightCount; i++)
            {
                var light = new GameObject("Explosion light").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.type = LightType.Point; light.color = new Color(1f, 0.58f, 0.25f); light.shadows = LightShadows.None; light.enabled = false;
                lights.Add(light); lightStart[i] = float.NegativeInfinity;
            }
        }

        // radius = gameplay blast radius; the fireball fills about a third of it so the blast stays readable.
        public void Explode(Vector3 center, float radius)
        {
            Explosions++;
            float r = Mathf.Max(0.5f, radius) * s.explosionScale, ball = r * 0.33f;
            bool grounded = CombatQueries.Raycast(new Ray(center + Vector3.up * 0.1f, Vector3.down), Mathf.Max(1.5f, ball) + 0.1f, ~0, null, out var ground);
            Vector3 up = grounded ? ground.normal : Vector3.up;

            BulletEffects.Emit(flash, center, Vector3.zero, ball * 3.6f, 0.09f, new Color(1f, 0.85f, 0.6f, 1f));
            BulletEffects.Emit(flash, center, Vector3.zero, ball * 2f, 0.14f, new Color(1f, 0.7f, 0.35f, 1f));
            for (int i = 0; i < s.fireballs; i++)
            {
                Vector3 d = Lift(Random.onUnitSphere, up, grounded);
                BulletEffects.Emit(fire, center + d * (ball * 0.25f), d * (ball * Random.Range(1.5f, 5.5f)) + Vector3.up * (ball * 0.6f),
                    ball * Random.Range(0.7f, 1.25f), Random.Range(0.35f, 0.8f), Color.white);
            }
            for (int i = 0; i < s.explosionSmoke; i++)
            {
                Vector3 d = Lift(Random.onUnitSphere, up, grounded);
                float shade = Random.Range(0.12f, 0.26f);
                BulletEffects.Emit(smoke, center + d * (ball * 0.35f), d * (ball * Random.Range(0.6f, 2.2f)) + Vector3.up * (ball * Random.Range(0.6f, 1.5f)),
                    ball * Random.Range(1f, 1.7f), Random.Range(1.3f, 2.8f), new Color(shade, shade, shade * 1.05f, 0.75f));
            }
            for (int i = 0; i < s.embers; i++)
                BulletEffects.Emit(embers, center, Lift(Random.onUnitSphere, up, grounded) * (r * Random.Range(0.8f, 3.2f)) + Vector3.up * (r * 0.4f),
                    Random.Range(0.02f, 0.05f), Random.Range(0.4f, 1.3f), s.sparkColor);
            for (int i = 0; i < s.debrisCount; i++) EmitChunk(center + up * 0.15f, (Lift(Random.onUnitSphere, up, grounded) + up * 0.7f) * (r * Random.Range(0.6f, 1.6f)));

            if (grounded)
            {
                Vector3 floor = ground.point + up * 0.04f;
                if (up.y > 0.9f)
                    ring.Emit(new ParticleSystem.EmitParams { position = floor, startSize = r * 2f, startLifetime = 0.32f, startColor = new Color(1f, 0.8f, 0.55f, 0.8f) }, 1);
                for (int i = 0; i < 24; i++)
                {
                    Vector3 side = Quaternion.AngleAxis(i * 15f + Random.Range(-6f, 6f), up) * Vector3.Cross(up, Mathf.Abs(up.x) > 0.9f ? Vector3.forward : Vector3.right).normalized;
                    var tint = s.dustColor; tint.a *= 0.8f;
                    BulletEffects.Emit(dust, floor + side * (ball * 0.4f) + up * 0.15f, side * (r * Random.Range(1.2f, 2f)) + up * 0.3f, ball * Random.Range(0.4f, 0.75f), Random.Range(0.6f, 1.3f), tint);
                }
                bullets.AddDecal(ground.collider, ground.point, up, r * s.scorchSize, s.scorch, s.scorchLifetime);
            }
            var light = lights[nextLight];
            light.transform.position = center + up * (ball * 0.4f); light.range = r * 2.5f; light.enabled = true;
            lightStart[nextLight] = Time.time; lightPower[nextLight] = s.explosionLight;
            nextLight = (nextLight + 1) % LightCount;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < lights.Count; i++)
            {
                if (!lights[i].enabled) continue;
                float t = (Time.time - lightStart[i]) / 0.45f;
                if (t >= 1f) { lights[i].enabled = false; continue; }
                lights[i].intensity = lightPower[i] * (1f - t) * (1f - t) * Random.Range(0.85f, 1f);
            }
        }

        // On the ground everything goes up and out instead of half of it vanishing into the floor.
        private static Vector3 Lift(Vector3 direction, Vector3 up, bool grounded)
        {
            float down = Vector3.Dot(direction, up);
            return grounded && down < 0f ? direction - up * (down * 1.8f) : direction;
        }

        private void EmitChunk(Vector3 position, Vector3 velocity)
        {
            float size = Random.Range(0.05f, 0.16f);
            debris.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startLifetime = Random.Range(1.2f, 2.6f),
                startSize3D = new Vector3(size, size * Random.Range(0.3f, 0.8f), size * Random.Range(0.5f, 1.3f)),
                rotation3D = Random.insideUnitSphere * 360f, startColor = Color.white,
            }, 1);
        }

        private static void Colors(ParticleSystem system, Color[] colors, float[] times, float[] alphas)
        {
            var c = new GradientColorKey[colors.Length]; var a = new GradientAlphaKey[colors.Length];
            for (int i = 0; i < colors.Length; i++) { c[i] = new GradientColorKey(colors[i], times[i]); a[i] = new GradientAlphaKey(alphas[i], i == colors.Length - 1 ? 1f : times[i]); }
            var gradient = new Gradient(); gradient.SetKeys(c, a);
            var module = system.colorOverLifetime; module.enabled = true; module.color = gradient;
        }

        private static void Spin(ParticleSystem system, float radiansPerSecond)
        {
            var module = system.rotationOverLifetime; module.enabled = true;
            module.z = new ParticleSystem.MinMaxCurve(-radiansPerSecond, radiansPerSecond);
        }
    }
}
