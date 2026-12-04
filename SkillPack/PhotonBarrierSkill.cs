using EntityStates;
using RoR2;
using RoR2.Projectile;
using System.Collections;
using UnityEngine.Networking;
using UnityEngine;

namespace SkillPack
{
    // Engineer utility alt "Photon Barrier": a floating device projects a curved, partial-sphere piece of the bubble shield,
    // blocking enemy projectiles for 10s, then the shield shrinks away and the device pops.
    public static class PhotonBarrierKit
    {
        public const float Width = 16f, Height = 9f, Thick = 0.3f, Lifetime = 10f, Shrink = 1.5f;
        public const float Rs = 8f, YawHalf = 62f, PitchHalf = 28f;   // a curved, partial sphere: part of a bubble, not a flat plate

        // The patch of a sphere (radius 1, +z forward) the barrier is made of, double-sided.
        public static Mesh CapMesh()
        {
            const int ys = 28, ps = 14;
            var verts = new Vector3[(ys + 1) * (ps + 1)];
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= ys; i++)
                for (int j = 0; j <= ps; j++)
                {
                    float yaw = Mathf.Lerp(-YawHalf, YawHalf, i / (float)ys) * Mathf.Deg2Rad;
                    float pit = Mathf.Lerp(-PitchHalf, PitchHalf, j / (float)ps) * Mathf.Deg2Rad;
                    verts[i * (ps + 1) + j] = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pit), Mathf.Sin(pit), Mathf.Cos(yaw) * Mathf.Cos(pit));
                }
            for (int i = 0; i < ys; i++)
                for (int j = 0; j < ps; j++)
                {
                    int a = i * (ps + 1) + j, b = a + 1, c = a + ps + 1, d = c + 1;
                    tris.AddRange(new[] { a, c, b, b, c, d });      // outside
                    tris.AddRange(new[] { a, b, c, b, d, c });      // inside
                }
            var m = new Mesh { name = "PhotonCap" };
            m.vertices = verts; m.triangles = tris.ToArray();
            var uv = new Vector2[verts.Length];
            for (int i = 0; i <= ys; i++) for (int j = 0; j <= ps; j++) uv[i * (ps + 1) + j] = new Vector2(i / (float)ys, j / (float)ps);
            m.uv = uv; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // The same slice, cut straight out of the bubble shield's own sphere mesh so the texture/UVs match the real bubble.
        public static Mesh CapFromSphere(Mesh sph)
        {
            try
            {
                if (!sph || !sph.isReadable) return null;
                var v = sph.vertices; var uv = sph.uv; var tr = sph.triangles;
                Vector3 c = sph.bounds.center;
                bool In(Vector3 p)
                {
                    var d = (p - c).normalized;
                    float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, pit = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
                    return d.z > 0f && Mathf.Abs(yaw) <= YawHalf && Mathf.Abs(pit) <= PitchHalf;
                }
                var map = new System.Collections.Generic.Dictionary<int, int>();
                var nv = new System.Collections.Generic.List<Vector3>(); var nuv = new System.Collections.Generic.List<Vector2>(); var nt = new System.Collections.Generic.List<int>();
                int Get(int i)
                {
                    if (!map.TryGetValue(i, out var k)) { k = nv.Count; map[i] = k; nv.Add((v[i] - c).normalized); nuv.Add(uv != null && uv.Length > i ? uv[i] : Vector2.zero); }
                    return k;
                }
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    if (!(In(v[tr[i]]) && In(v[tr[i + 1]]) && In(v[tr[i + 2]]))) continue;
                    int a = Get(tr[i]), b = Get(tr[i + 1]), d = Get(tr[i + 2]);
                    nt.AddRange(new[] { a, b, d, a, d, b });   // both sides
                }
                if (nt.Count < 30) return null;
                var m = new Mesh { name = "PhotonCapBubble" };
                m.SetVertices(nv); m.SetUVs(0, nuv); m.SetTriangles(nt, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
            catch { return null; }
        }

        public static GameObject Emitter;

        public static void Register()
        {
            try
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
                if (src && src.GetComponent<RoR2.Projectile.ProjectileController>())
                {
                    Emitter = R2API.PrefabAPI.InstantiateClone(src, "PhotonEmitter", true);
                    foreach (var bw in Emitter.GetComponentsInChildren<BuffWard>(true)) Object.Destroy(bw);
                    HideSphere(Emitter);
                    var rb = Emitter.GetComponent<Rigidbody>(); if (rb) rb.useGravity = false;   // the zero-gravity emitter
                    var pc = Emitter.GetComponent<RoR2.Projectile.ProjectileController>();
                    if (pc && pc.ghostPrefab)
                    {
                        var g = R2API.PrefabAPI.InstantiateClone(pc.ghostPrefab, "PhotonEmitterGhost", false);
                        HideSphere(g); pc.ghostPrefab = g;
                    }
                    Emitter.AddComponent<PhotonEmitterBehaviour>();
                    R2API.ContentAddition.AddProjectile(Emitter);
                }
                else Plugin.Log.LogWarning("Photon Barrier: EngiBubbleShield is not a projectile, using a simple device instead.");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Photon emitter: " + e.Message); Emitter = null; }
            Kit.Reg("RoR2/Base/Engi/EngiBody.prefab", "utility", "EngiPhotonBarrier", "Photon Barrier",
                "Deploy a floating device that projects a <style=cIsUtility>curved, partial-sphere barrier</style> out in front of it, " +
                "<style=cIsUtility>blocking enemy projectiles</style> for 10s. The device stays until the shield shrinks away, then it pops. Holds 3 charges.",
                typeof(PhotonBarrierState), 8f, "RoR2/Base/Engi/EngiBodyPlaceBubbleShield.asset", "Weapon", false, true, 3);
            SkillOps.Add("photonbarrier", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Run(o, a, b)));
        }

        // hides the bubble's big sphere so only the device model remains
        static void HideSphere(GameObject go)
        {
            Mesh big = null; float bigR = 0f;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            { if (!mf.sharedMesh) continue; float r = mf.sharedMesh.bounds.extents.x * Mathf.Abs(mf.transform.lossyScale.x); if (r > bigR) { bigR = r; big = mf.sharedMesh; } }
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (big && mf.sharedMesh == big) { var mr = mf.GetComponent<MeshRenderer>(); if (mr) mr.enabled = false; }
        }

        public static IEnumerator Run(GameObject owner, Vector3 basePos, Vector3 fwd, GameObject deviceProjectile = null)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            var rot = Quaternion.LookRotation(fwd);
            Vector3 center = basePos + Vector3.up * 0.3f;   // the wall is centred right in front of the device, at its height

            // device + barrier visuals borrowed from the Engineer's bubble
            GameObject root = new GameObject("PhotonBarrier");
            root.transform.position = basePos; root.transform.rotation = rot;
            GameObject rect = null;
            try
            {
                var src = deviceProjectile ? null : Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
                Mesh bigMesh = null; Material[] mats = null; float bigR = 0f;
                if (src)
                {
                    var dev = Object.Instantiate(src, root.transform);
                    dev.transform.localPosition = Vector3.zero; dev.transform.localRotation = Quaternion.identity;
                    dev.transform.localScale = Vector3.one * 0.6f;
                    foreach (var c in dev.GetComponentsInChildren<Component>(true))
                        if (!(c is Transform) && !(c is Renderer) && !(c is MeshFilter) && !(c is ParticleSystem)) { try { Object.Destroy(c); } catch { } }
                    // the bubble's big sphere: remember its look, then hide it
                    foreach (var mf in dev.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var mr = mf.GetComponent<MeshRenderer>();
                        if (!mf.sharedMesh || !mr) continue;
                        float rr = mf.sharedMesh.bounds.extents.x * Mathf.Abs(mf.transform.lossyScale.x);
                        if (rr > bigR) { bigR = rr; bigMesh = mf.sharedMesh; mats = mr.sharedMaterials; }
                    }
                    foreach (var mf in dev.GetComponentsInChildren<MeshFilter>(true))
                        if (mf.sharedMesh == bigMesh && bigMesh) Object.Destroy(mf.GetComponent<MeshRenderer>());
                    foreach (var ps in dev.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop();
                }
                if (mats == null)
                {
                    var bs = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
                    float br = 0f;
                    if (bs) foreach (var mf in bs.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var mr = mf.GetComponent<MeshRenderer>(); if (!mf.sharedMesh || !mr) continue;
                        float rr = mf.sharedMesh.bounds.extents.x * Mathf.Abs(mf.transform.lossyScale.x);
                        if (rr > br) { br = rr; mats = mr.sharedMaterials; bigMesh = mf.sharedMesh; }
                    }
                }
                rect = new GameObject("PhotonRect");
                rect.transform.SetParent(root.transform, false);
                rect.transform.localPosition = new Vector3(0f, 0.3f, 0f);
                rect.AddComponent<MeshFilter>().sharedMesh = CapFromSphere(bigMesh) ?? CapMesh();
                Plugin.Log.LogInfo("Photon barrier mesh: " + (bigMesh ? bigMesh.name + " readable=" + bigMesh.isReadable : "none"));
                var rend = rect.AddComponent<MeshRenderer>();
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (mats != null && mats.Length > 0)
                {
                    var cp = new Material[mats.Length];
                    for (int i = 0; i < cp.Length; i++) { cp[i] = mats[i] ? new Material(mats[i]) : null; if (cp[i] && cp[i].HasProperty("_Cull")) cp[i].SetFloat("_Cull", 0f); }
                    rend.sharedMaterials = cp;
                }
                rect.transform.localScale = Vector3.one * Rs;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Photon barrier visual: " + e.Message); }

            float t = 0f;
            var mask = LayerIndex.projectile.mask;
            var fx = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/OmniExplosionVFXMinorConstruct.prefab");
            while (t < Lifetime && root)
            {
                // shrink away over the last stretch
                float k = t > Lifetime - Shrink ? Mathf.Clamp01((Lifetime - t) / Shrink) : 1f;
                if (rect) rect.transform.localScale = Vector3.one * (Rs * k);
                if (k > 0.05f)
                    foreach (var c in Physics.OverlapSphere(center, Rs * k + 1.5f, mask, QueryTriggerInteraction.Collide))
                    {
                        var pc = c.GetComponentInParent<RoR2.Projectile.ProjectileController>();
                        if (!pc) continue;
                        var tf = pc.GetComponent<TeamFilter>();
                        if (tf && tf.teamIndex == body.teamComponent.teamIndex) continue;
                        // only inside the curved patch's wedge (so a fast shot can't skip through the thin shell)
                        Vector3 lp = Quaternion.Inverse(rot) * (pc.transform.position - center);
                        float mag = lp.magnitude;
                        if (mag < 0.01f || mag > Rs * k + 1.5f) continue;
                        float yaw = Mathf.Atan2(lp.x, lp.z) * Mathf.Rad2Deg, pit = Mathf.Asin(Mathf.Clamp(lp.y / mag, -1f, 1f)) * Mathf.Rad2Deg;
                        if (Mathf.Abs(yaw) > YawHalf || Mathf.Abs(pit) > PitchHalf) continue;
                        if (fx) EffectManager.SpawnEffect(fx, new EffectData { origin = pc.transform.position, scale = 0.8f }, true);
                        Object.Destroy(pc.gameObject);
                    }
                t += 0.05f;
                yield return new WaitForSeconds(0.05f);
            }
            Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", basePos, 1.2f);   // the device pops
            if (root) Object.Destroy(root);
            if (deviceProjectile) Object.Destroy(deviceProjectile);
        }
    }

    // Rides on the thrown emitter: it flies without gravity to the aim point, hangs there and launches the rectangle.
    public class PhotonEmitterBehaviour : MonoBehaviour
    {
        float age; bool stopped; Vector3 fwd;
        void Start() { fwd = transform.forward; fwd.y = 0f; }
        void OnCollisionEnter(Collision c) { Stop(); }
        void FixedUpdate() { age += Time.fixedDeltaTime; if (age >= 0.6f) Stop(); }
        void Stop()
        {
            if (stopped || !NetworkServer.active) return;
            stopped = true;
            var rb = GetComponent<Rigidbody>(); if (rb) { rb.velocity = Vector3.zero; rb.isKinematic = true; }
            var pc = GetComponent<RoR2.Projectile.ProjectileController>();
            var simple = GetComponent<RoR2.Projectile.ProjectileSimple>(); if (simple) simple.enabled = false;
            // the device must hang there until the shield is gone: nothing else may remove it
            foreach (var d in GetComponents<DestroyOnTimer>()) d.enabled = false;
            foreach (var d in GetComponents<ProjectileImpactExplosion>()) d.enabled = false;
            foreach (var d in GetComponents<ProjectileStickOnImpact>()) d.enabled = false;
            foreach (var d in GetComponents<Collider>()) d.enabled = false;
            Plugin.Instance.StartCoroutine(PhotonBarrierKit.Run(pc ? pc.owner : null, transform.position - Vector3.up * 0.3f, fwd, gameObject));
        }
    }

    public class PhotonBarrierState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.5f, false);
            TryPlay(new[] { "Gesture, Override" }, new[] { "PlaceBubbleShield", "PlaceTurret" }, 0.4f);
            if (!isAuthority) return;
            var ray = GetAimRay();
            Vector3 p = ray.origin + ray.direction * 18f;
            float dist = 18f;
            if (Physics.Raycast(ray, out var h, 25f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) { p = h.point; dist = h.distance; }
            if (PhotonBarrierKit.Emitter)
            {
                // toss the emitter at the aim point; it floats there and launches the barrier
                var dir = ray.direction;
                float speed = Mathf.Max(8f, dist / 0.6f);
                ProjectileManager.instance.FireProjectile(PhotonBarrierKit.Emitter, ray.origin, Util.QuaternionSafeLookRotation(dir), gameObject, 0f, 0f, false,
                    DamageColorIndex.Default, null, speed);
            }
            else
            {
                float lift = 2.5f;
                if (Physics.Raycast(p, Vector3.down, out var g, 40f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p = new Vector3(p.x, Mathf.Max(p.y, g.point.y + lift), p.z);
                Op("photonbarrier", p, ray.direction);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.35f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
