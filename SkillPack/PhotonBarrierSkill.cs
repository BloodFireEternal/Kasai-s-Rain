using EntityStates;
using RoR2;
using System.Collections;
using UnityEngine;

namespace SkillPack
{
    // Engineer utility alt "Photon Barrier": a floating device projects a flat rectangular version of the bubble shield,
    // blocking enemy projectiles for 10s, then the shield shrinks away and the device pops.
    public static class PhotonBarrierKit
    {
        public const float Width = 16f, Height = 9f, Thick = 0.3f, Lifetime = 10f, Shrink = 1.5f;

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Engi/EngiBody.prefab", "utility", "EngiPhotonBarrier", "Photon Barrier",
                "Deploy a floating device that projects a <style=cIsUtility>flat rectangular barrier</style> in the air, " +
                "<style=cIsUtility>blocking enemy projectiles</style> for 10s. The shield then shrinks and the device pops. Holds 3 charges.",
                typeof(PhotonBarrierState), 8f, "RoR2/Base/Engi/EngiBodyPlaceBubbleShield.asset", "Weapon", false, true, 3);
            SkillOps.Add("photonbarrier", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Run(o, a, b)));
        }

        static IEnumerator Run(GameObject owner, Vector3 basePos, Vector3 fwd)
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
                var src = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiBubbleShield.prefab");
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
            if (Physics.Raycast(ray, out var h, 25f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p = h.point + h.normal * 0.5f;
            // the device floats in mid air: at least 2.5m up from whatever is below
            float lift = 2.5f;
            if (Physics.Raycast(p, Vector3.down, out var g, 40f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p = new Vector3(p.x, Mathf.Max(p.y, g.point.y + lift), p.z);
            Op("photonbarrier", p, ray.direction);
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.35f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
