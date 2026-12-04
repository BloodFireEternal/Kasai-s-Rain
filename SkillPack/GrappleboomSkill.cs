using EntityStates;
using RoR2;
using System.Collections;
using UnityEngine;

namespace SkillPack
{
    // Loader primary "Grappleboom": the gauntlet is launched like the grapple, but it cannot grab. It just punches a long way out.
    public static class GrappleboomKit
    {
        public const float Reach = 16f, Coef = 3.2f;

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Loader/LoaderBody.prefab", "primary", "LoaderGrappleboom", "Grappleboom",
                "Launch your gauntlet like the grapple, but it cannot grab: it simply <style=cIsDamage>punches</style> the first enemy up to " +
                "<style=cIsUtility>16m</style> away for <style=cIsDamage>320% damage</style>.",
                typeof(GrappleboomState), 0f, "RoR2/Base/Loader/SwingFist.asset", "Weapon", true, false);
            SkillOps.Add("boom", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Punch(o, a, b)));
        }

        static IEnumerator Punch(GameObject owner, Vector3 origin, Vector3 dir)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            dir.Normalize();
            Vector3 end = origin + dir * Reach;
            HealthComponent target = null; float best = Reach;
            if (Physics.SphereCastAll(origin, 1.1f, dir, Reach, LayerIndex.entityPrecise.mask | LayerIndex.world.mask, QueryTriggerInteraction.Collide) is var hs)
            {
                foreach (var h in hs)
                {
                    if (h.distance >= best) continue;
                    var hb = h.collider.GetComponent<HurtBox>();
                    var hc = hb ? hb.healthComponent : null;
                    if (hc) { if (!hc.alive || hc.body.teamComponent.teamIndex == body.teamComponent.teamIndex) continue; target = hc; best = h.distance; end = hc.body.corePosition; }
                    else if (!h.collider.isTrigger) { best = h.distance; target = null; end = h.point; }   // wall stops it
                }
            }
            if (target)
            {
                Kit.Hit(target, owner, body.damage * Coef, dir * 1800f, DamageType.Generic, 1f);
                Kit.Fx("RoR2/Base/Common/VFX/OmniImpactVFX.prefab", end, 1.3f);
            }
            // fist flies out and back
            var fist = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(fist.GetComponent<Collider>());
            fist.transform.localScale = Vector3.one * 0.6f;
            var rd = fist.GetComponent<Renderer>(); rd.material.color = new Color(1f, 0.85f, 0.2f);
            var lr = fist.AddComponent<LineRenderer>();
            lr.positionCount = 2; lr.widthMultiplier = 0.12f; lr.useWorldSpace = true;
            var mat = Plugin.Load<Material>("RoR2/Base/Loader/matLightningLongYellow.mat");
            lr.material = mat ? mat : new Material(Shader.Find("Sprites/Default"));
            float t = 0f, out_ = 0.08f, back = 0.1f;
            while (t < out_ + back && fist)
            {
                Vector3 start = body ? body.corePosition + dir * 0.8f : origin;
                float k = t < out_ ? t / out_ : 1f - (t - out_) / back;
                fist.transform.position = Vector3.Lerp(start, end, k);
                lr.SetPosition(0, start); lr.SetPosition(1, fist.transform.position);
                t += Time.deltaTime;
                yield return null;
            }
            if (fist) Object.Destroy(fist);
        }
    }

    public class GrappleboomState : KState
    {
        float dur;
        public override void OnEnter()
        {
            base.OnEnter();
            dur = 0.5f / attackSpeedStat;
            StartAimMode(1f, false);
            TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "SwingFist", "SwingFistRight" }, dur);
            if (isAuthority) { var r = GetAimRay(); Op("boom", r.origin, r.direction); }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= dur) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
