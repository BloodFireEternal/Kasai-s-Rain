using EntityStates;
using RoR2;
using RoR2.Projectile;
using System.Collections;
using UnityEngine.Networking;
using UnityEngine;

namespace SkillPack
{
    // Engineer utility alt "Photon Barrier": a floating device projects a flat rectangular version of the bubble shield,
    // blocking enemy projectiles for 10s, then the shield shrinks away and the device pops.
    public static class PhotonBarrierKit
    {
        public const float Width = 16f, Height = 9f, Thick = 0.3f, Lifetime = 10f, Shrink = 1.5f;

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
                "Deploy a floating device that projects a <style=cIsUtility>flat rectangular barrier</style> in the air, " +
                "<style=cIsUtility>blocking enemy projectiles</style> for 10s. The shield then shrinks and the device pops. Holds 3 charges.",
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
            Vector3 center = basePos + Vector3.up * (Height * 0.5f);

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
                        if (rr > br) { br = rr; mats = mr.sharedMaterials; }
                    }
                }
                rect = new GameObject("PhotonRect");
                rect.transform.SetParent(root.transform, false);
                rect.transform.localPosition = new Vector3(0f, Height * 0.5f, 0f);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var mesh = cube.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(cube);
                rect.AddComponent<MeshFilter>().sharedMesh = mesh;
                var rend = rect.AddComponent<MeshRenderer>();
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (mats != null && mats.Length > 0) rend.sharedMaterials = mats;
                rect.transform.localScale = new Vector3(Width, Height, Thick);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Photon barrier visual: " + e.Message); }

            float t = 0f;
            var mask = LayerIndex.projectile.mask;
            var fx = Plugin.Load<GameObject>("RoR2/DLC1/MajorAndMinorConstruct/OmniExplosionVFXMinorConstruct.prefab");
            while (t < Lifetime && root)
            {
                // shrink away over the last stretch
                float k = t > Lifetime - Shrink ? Mathf.Clamp01((Lifetime - t) / Shrink) : 1f;
                if (rect) rect.transform.localScale = new Vector3(Width * k, Height * k, Thick);
                if (k > 0.05f)
                    foreach (var c in Physics.OverlapBox(center, new Vector3(Width * 0.5f * k, Height * 0.5f * k, 0.6f), rot, mask, QueryTriggerInteraction.Collide))
                    {
                        var pc = c.GetComponentInParent<RoR2.Projectile.ProjectileController>();
                        if (!pc) continue;
                        var tf = pc.GetComponent<TeamFilter>();
                        if (tf && tf.teamIndex == body.teamComponent.teamIndex) continue;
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
