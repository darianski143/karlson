using System.Collections.Generic;
using UnityEngine;

namespace Jimmy.Combat
{
    // Pooled ejected casings. They have no colliders or rigidbodies on purpose: hitscan, pickups and thrown weapons
    // must never hit one. A short ray per frame is enough for a bounce.
    public sealed class WeaponCasings : MonoBehaviour
    {
        public const int Capacity = 24;
        private const float Lifetime = 2.5f, Shrink = 0.4f, Gravity = 9.81f, Bounce = 0.35f;

        private sealed class Casing
        {
            public Transform transform; public MeshRenderer renderer; public Transform ignore;
            public Vector3 velocity, spin, size; public float age; public bool resting;
        }

        private static WeaponCasings instance;
        private readonly List<Casing> pool = new List<Casing>();
        private int next;
        private Mesh mesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public static void Eject(WeaponFireAnimation animation, Transform port, Transform weapon, Transform owner, Vector3 inherited)
        {
            if (!Application.isPlaying) return;
            if (instance == null) instance = new GameObject("Weapon casings").AddComponent<WeaponCasings>();
            instance.Spawn(animation, port, weapon, owner, inherited);
        }

        private void Spawn(WeaponFireAnimation animation, Transform port, Transform weapon, Transform owner, Vector3 inherited)
        {
            Casing c;
            if (pool.Count < Capacity) { c = Create(); pool.Add(c); }
            else { c = pool[next]; next = (next + 1) % Capacity; }
            // Unity's cylinder is 1 m wide and 2 m tall.
            c.size = new Vector3(animation.casingSize.x, animation.casingSize.y * 0.5f, animation.casingSize.x);
            c.transform.localScale = c.size;
            c.transform.SetPositionAndRotation(port.position, weapon.rotation * Quaternion.Euler(90f, 0f, 0f));
            c.velocity = inherited + weapon.rotation * (animation.ejectVelocity * Random.Range(0.85f, 1.15f)) + Random.insideUnitSphere * 0.15f;
            c.spin = Random.onUnitSphere * Random.Range(500f, 1100f);
            c.age = 0f; c.resting = false; c.ignore = owner;
            c.renderer.sharedMaterial = animation.casingMaterial;
            c.transform.gameObject.SetActive(true);
        }

        private Casing Create()
        {
            if (mesh == null)
            {
                var source = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                source.GetComponent<Collider>().enabled = false;
                mesh = source.GetComponent<MeshFilter>().sharedMesh;
                Destroy(source);
            }
            var go = new GameObject("Casing");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new Casing { transform = go.transform, renderer = renderer };
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            foreach (var c in pool)
            {
                if (!c.transform.gameObject.activeSelf) continue;
                c.age += dt;
                if (c.age >= Lifetime) { c.transform.gameObject.SetActive(false); continue; }
                c.transform.localScale = c.size * Mathf.Clamp01((Lifetime - c.age) / Shrink);
                if (c.resting) continue;
                c.velocity += Vector3.down * (Gravity * dt);
                Vector3 step = c.velocity * dt, position = c.transform.position;
                float length = step.magnitude;
                if (length > 1e-5f && Physics.Raycast(position, step / length, out var hit, length + c.size.x, ~0, QueryTriggerInteraction.Ignore) &&
                    (c.ignore == null || !hit.transform.IsChildOf(c.ignore)))
                {
                    c.transform.position = hit.point + hit.normal * (c.size.x * 0.5f);
                    c.velocity = Vector3.Reflect(c.velocity, hit.normal) * Bounce;
                    c.spin *= 0.5f;
                    if (hit.normal.y > 0.6f && c.velocity.sqrMagnitude < 0.25f)
                    {
                        c.resting = true;
                        Vector3 flat = Vector3.ProjectOnPlane(c.transform.up, hit.normal);
                        c.transform.rotation = Quaternion.FromToRotation(Vector3.up, flat.sqrMagnitude > 1e-4f ? flat : Vector3.right);
                    }
                }
                else c.transform.position = position + step;
                if (!c.resting) c.transform.Rotate(c.spin * dt, Space.World);
            }
        }
    }
}
