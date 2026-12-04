using EntityStates;
using RoR2;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Loader utility "Clap": hold the utility key (Shift) to charge, release to clap. A super electro slap sends electric tethers
    // from your gauntlets into enemies inside a 30m cone in front of you.
    public static class ClapKit
    {
        public const float Range = 30f, HalfAngle = 35f;
        public const int MaxTargets = 8;

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Loader/LoaderBody.prefab", "utility", "LoaderClap", "Clap",
                "<style=cIsUtility>Hold</style> to charge, release to clap your gauntlets in a <style=cIsDamage>super electro slap</style>. " +
                "Electric tethers lash up to 8 enemies in a <style=cIsUtility>30m cone</style> for <style=cIsDamage>300%-700% damage</style> (more with charge) and <style=cIsDamage>shock</style> them.",
                typeof(ClapState), 8f, "RoR2/Base/Loader/ChargeZapFist.asset", "Weapon", true, true);
            SkillOps.Add("clap", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Fire(o, a, b, f1)));
        }

        static IEnumerator Fire(GameObject owner, Vector3 origin, Vector3 dir, float charge)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            float dmg = Mathf.Lerp(3f, 7f, Mathf.Clamp01(charge));
            var hits = new List<HealthComponent>();
            foreach (var hc in Kit.Enemies(owner, origin, Range))
            {
                Vector3 to = hc.body.corePosition - origin;
                if (Vector3.Angle(dir, to) <= HalfAngle) hits.Add(hc);
            }
            hits.Sort((x, y) => Vector3.Distance(origin, x.body.corePosition).CompareTo(Vector3.Distance(origin, y.body.corePosition)));
            if (hits.Count > MaxTargets) hits.RemoveRange(MaxTargets, hits.Count - MaxTargets);

            Kit.Fx("RoR2/Base/Common/VFX/OmniImpactVFXLightning.prefab", origin, 1.6f);
            var mat = Plugin.Load<Material>("RoR2/Base/Common/VFX/matLightningLongBlue.mat");
            var lines = new List<(LineRenderer lr, HealthComponent hc)>();
            foreach (var hc in hits)
            {
                Kit.Hit(hc, owner, body.damage * dmg, dir * 600f, DamageType.Shock5s, 1f);
                Kit.Fx("RoR2/Base/Common/VFX/OmniImpactVFXLightning.prefab", hc.body.corePosition, 1f);
                var go = new GameObject("ClapTether");
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 10; lr.widthMultiplier = 0.5f; lr.useWorldSpace = true; lr.textureMode = LineTextureMode.Tile;
                lr.material = mat ? mat : new Material(Shader.Find("Sprites/Default"));
                lr.startColor = lr.endColor = new Color(0.6f, 0.8f, 1f);
                lines.Add((lr, hc));
            }
            float t = 0f;
            while (t < 0.45f)
            {
                float fade = 1f - t / 0.45f;
                foreach (var (lr, hc) in lines)
                {
                    if (!lr) continue;
                    Vector3 end = hc && hc.body ? hc.body.corePosition : origin + dir * 5f;
                    for (int i = 0; i < lr.positionCount; i++)
                    {
                        float u = i / (float)(lr.positionCount - 1);
                        Vector3 j = (i == 0 || i == lr.positionCount - 1) ? Vector3.zero : Random.insideUnitSphere * 0.5f;
                        lr.SetPosition(i, Vector3.Lerp(origin, end, u) + j);
                    }
                    lr.widthMultiplier = 0.5f * fade;
                }
                t += 0.03f;
                yield return new WaitForSeconds(0.03f);
            }
            foreach (var (lr, _) in lines) if (lr) Object.Destroy(lr.gameObject);
        }
    }

    public class ClapState : KState
    {
        const float Min = 0.3f, Max = 1.2f;
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(1f, false);
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            StartAimMode(0.5f, false);
            if (!isAuthority) return;
            bool held = inputBank && inputBank.skill3.down;
            if (fixedAge >= Max || (!held && fixedAge >= Min)) { Clap(); return; }
            if (!held) outer.SetNextStateToMain();   // tapped too briefly: nothing spent
        }
        void Clap()
        {
            var ray = GetAimRay();
            Op("clap", ray.origin, ray.direction.normalized, Mathf.Clamp01((fixedAge - Min) / (Max - Min)));
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}
