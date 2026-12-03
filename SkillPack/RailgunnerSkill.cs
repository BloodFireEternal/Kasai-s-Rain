using EntityStates;
using R2API;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Railgunner primaries: XQR Scatter Round System (charged homing volley) and XQR Smart Bolt System (weakpoint tagging bolt).
    public static class RailgunnerKit
    {
        const string Body = "RoR2/DLC1/Railgunner/RailgunnerBody.prefab";
        const string StockProj = "RoR2/DLC1/Railgunner/RailgunnerPistolProjectile.prefab";
        public static GameObject ScatterProj, BoltProj;

        static GameObject MakeHoming(string name, bool addMarker)
        {
            var src = Plugin.Load<GameObject>(StockProj);
            if (!src) return null;
            var p = PrefabAPI.InstantiateClone(src, name, true);
            if (!p.GetComponent<ProjectileTargetComponent>()) p.AddComponent<ProjectileTargetComponent>();
            var finder = p.GetComponent<ProjectileDirectionalTargetFinder>();
            if (!finder)
            {
                finder = p.AddComponent<ProjectileDirectionalTargetFinder>();
                finder.lookRange = 70f; finder.lookCone = 70f; finder.targetSearchInterval = 0.15f;
                finder.onlySearchIfNoTarget = true; finder.allowTargetLoss = false; finder.testLoS = false;
            }
            var steer = p.GetComponent<ProjectileSteerTowardTarget>();
            if (!steer) { steer = p.AddComponent<ProjectileSteerTowardTarget>(); steer.rotationSpeed = 300f; }
            else steer.rotationSpeed = Mathf.Max(steer.rotationSpeed, 300f);
            var simple = p.GetComponent<ProjectileSimple>();
            if (simple) { simple.lifetime = 4f; }
            if (addMarker) p.AddComponent<SmartBoltMarker>();
            ContentAddition.AddProjectile(p);
            return p;
        }

        public static void Register()
        {
            ScatterProj = MakeHoming("XQRScatterRound", false);
            BoltProj = MakeHoming("XQRSmartBolt", true);
            const string icon = "RoR2/DLC1/Railgunner/RailgunnerBodyFirePistol.asset";
            var scatter = Kit.Reg(Body, "primary", "RailgunnerScatterRound", "XQR Scatter Round System",
                "<style=cIsUtility>Hold</style> to charge up to <style=cIsDamage>16 homing shots</style> (<style=cIsUtility>0.25s</style> each, 4s for a full load). Release to blast <style=cIsDamage>every charged shot at once</style> for <style=cIsDamage>60% damage</style> each.",
                typeof(ScatterRoundState), 0.3f, icon, "Weapon", true, true);
            var bolt = Kit.Reg(Body, "primary", "RailgunnerSmartBolt", "XQR Smart Bolt System",
                "Fire a homing bolt for <style=cIsDamage>120% damage</style>. Enemies it hits gain a visible <style=cIsDamage>weakpoint</style> - every one of your hits on them is a <style=cIsDamage>guaranteed critical strike</style> until they die.",
                typeof(SmartBoltState), 0.2f, icon, "Weapon", true, false);
            Kit.Try("Railgunner icons", () =>
            {
                var s = Plugin.IconOf(icon);
                if (!s) return;
                if (scatter != null) scatter.icon = IconKit.Map(s, c => IconKit.Hue(c, 0.12f, 1.3f));
                if (bolt != null) bolt.icon = IconKit.Map(s, c => IconKit.Hue(c, 0.0f, 1.5f));
            });
            Kit.Try("Smart bolt hooks", SmartBoltMarker.Hook);
        }
    }

    public class SmartBoltMarker : MonoBehaviour
    {
        public static void Hook()
        {
            GlobalEventManager.onServerDamageDealt += report =>
            {
                try
                {
                    var di = report.damageInfo;
                    if (di == null || !di.inflictor || !di.inflictor.GetComponent<SmartBoltMarker>()) return;
                    var vb = report.victimBody;
                    if (!vb || !vb.healthComponent || !vb.healthComponent.alive) return;
                    var wp = vb.GetComponent<SmartWeakpoint>();
                    if (!wp) wp = vb.gameObject.AddComponent<SmartWeakpoint>();
                    wp.Attach(di.attacker, di.position);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Smart bolt attach: " + e.Message); }
            };
            var h = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.smartbolt");
            var m = typeof(HealthComponent).GetMethod("TakeDamage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (m != null) h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(SmartBoltMarker).GetMethod(nameof(Prefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            else Plugin.Log.LogWarning("Smart bolt: TakeDamage not found.");
        }

        static void Prefix(HealthComponent __instance, DamageInfo damageInfo)
        {
            if (damageInfo == null || !damageInfo.attacker || !__instance || !__instance.body) return;
            var wp = __instance.body.GetComponent<SmartWeakpoint>();
            if (wp && wp.Owner == damageInfo.attacker) damageInfo.crit = true;
        }
    }

    // Lives on a tagged enemy; the glowing mark sits where the bolt landed and follows the enemy.
    public class SmartWeakpoint : MonoBehaviour
    {
        public GameObject Owner;
        GameObject mark; Transform ring;

        public void Attach(GameObject owner, Vector3 worldPos)
        {
            Owner = owner;
            if (mark) Destroy(mark);
            var body = GetComponent<CharacterBody>();
            var root = body && body.coreTransform ? body.coreTransform : transform;
            mark = new GameObject("SmartWeakpoint");
            mark.transform.SetParent(root, false);
            mark.transform.position = worldPos == Vector3.zero ? root.position : worldPos;
            var mat = Plugin.Load<Material>("RoR2/Base/Common/VFX/matCritImpact.mat");
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(mark.transform, false);
            dot.transform.localScale = Vector3.one * 0.35f;
            var ringObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ringObj.GetComponent<Collider>());
            ringObj.transform.SetParent(mark.transform, false);
            ringObj.transform.localScale = Vector3.one * 0.7f;
            ring = ringObj.transform;
            foreach (var r in mark.GetComponentsInChildren<Renderer>())
            {
                if (mat) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var l = mark.AddComponent<Light>();
            l.color = new Color(1f, 0.15f, 0.1f); l.range = 5f; l.intensity = 2f;
        }

        void Update()
        {
            if (ring) ring.localScale = Vector3.one * (0.55f + 0.2f * Mathf.Sin(Time.time * 8f));
        }

        void OnDestroy() { if (mark) Destroy(mark); }
    }

    public class SmartBoltState : KState
    {
        float dur; bool fired0;
        public override void OnEnter()
        {
            base.OnEnter();
            dur = 0.45f / Mathf.Max(0.5f, attackSpeedStat);
            StartAimMode(1.5f, false);
            PlayEsc("RoR2/DLC1/Railgunner/EntityStates.Railgunner.Weapon.FirePistol.asset", "FirePistol", dur);
            if (isAuthority && RailgunnerKit.BoltProj)
            {
                var r = GetAimRay();
                ProjectileManager.instance.FireProjectile(RailgunnerKit.BoltProj, r.origin, Util.QuaternionSafeLookRotation(r.direction), gameObject, damageStat * 1.2f, 300f, RollCrit());
                fired0 = true;
            }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (isAuthority && fixedAge >= dur) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class ScatterRoundState : KState
    {
        const int Max = 16; const float Per = 0.25f;
        int shots; bool released; float fireTime;
        public override void OnEnter() { base.OnEnter(); StartAimMode(5f, false); }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            if (!released)
            {
                StartAimMode(1f, false);
                shots = Mathf.Min(Max, Mathf.FloorToInt(fixedAge / Per));
                if (characterBody) characterBody.SetSpreadBloom(shots / (float)Max, false);
                if (!inputBank || !inputBank.skill1.down)
                {
                    released = true; fireTime = fixedAge;
                    Fire(Mathf.Max(1, shots));
                }
            }
            else if (fixedAge >= fireTime + 0.3f) outer.SetNextStateToMain();
        }
        void Fire(int n)
        {
            PlayEsc("RoR2/DLC1/Railgunner/EntityStates.Railgunner.Weapon.FirePistol.asset", "FirePistol", 0.3f);
            if (!RailgunnerKit.ScatterProj) return;
            var r = GetAimRay();
            bool crit = RollCrit();
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Util.ApplySpread(r.direction, 0f, 4f + n * 0.5f, 1f, 1f, 0f, 0f);
                ProjectileManager.instance.FireProjectile(RailgunnerKit.ScatterProj, r.origin, Util.QuaternionSafeLookRotation(d), gameObject, damageStat * 0.6f, 100f, crit);
            }
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}
