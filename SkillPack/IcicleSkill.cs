using EntityStates;
using R2API;
using RoR2;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Artificer primary alt: a rapid stream of tiny piercing ice spears. Up to 3 spears form at once, staggered
    // (when the first is fired the second is 67% formed and the third 34% formed).
    public static class IcicleKit
    {
        public static GameObject Tracer;
        public static readonly Color Ice = new Color(0.55f, 0.85f, 1f);

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Mage/MageBody.prefab", "primary", "MageIcicle", "Icepicks",
                "<style=cIsUtility>Hold</style> to loose a rapid stream of tiny <style=cIsDamage>piercing</style> ice spears for <style=cIsDamage>35% damage</style> each, <style=cIsUtility>chilling</style> what they hit. Up to <style=cIsUtility>3 spears</style> form at once, each one a third further along than the last.",
                typeof(IcicleState), 0f, "RoR2/Base/Mage/MageBodyIceBomb.asset", "Weapon", true, false);
            Kit.Try("Icicle tracer", () =>
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Commando/TracerCommandoDefault.prefab");
                if (!src) return;
                Tracer = PrefabAPI.InstantiateClone(src, "IcicleTracer", false);
                XiColor.RecolorObject(Tracer, c => { var o = Ice; o.a = c.a; return o; });
                foreach (var lr in Tracer.GetComponentsInChildren<LineRenderer>(true))
                {
                    lr.startColor = lr.endColor = Ice;
                    lr.widthMultiplier *= 0.6f;
                }
                if (Tracer.GetComponent<EffectComponent>()) ContentAddition.AddEffect(Tracer);
                else Tracer = null;
            });
        }
    }

    public class IcicleState : KState
    {
        const int Slots = 3;
        float interval;
        readonly List<float> births = new List<float>();   // birth times in units of intervals
        readonly List<GameObject> spears = new List<GameObject>();
        Transform muzzle;
        float nextBirth;
        static GameObject spearPrefab;

        GameObject MakeSpear()
        {
            GameObject go;
            if (!spearPrefab)
            {
                spearPrefab = Plugin.Load<GameObject>("RoR2/Junk/Mage/MageIceBoltGhost.prefab") ?? Plugin.Load<GameObject>("RoR2/Base/Mage/MageIceBombGhost.prefab");
            }
            if (spearPrefab)
            {
                go = Object.Instantiate(spearPrefab);
                foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
                    if (c is RoR2.Projectile.ProjectileGhostController || c is VFXAttributes || c is DestroyOnTimer) Object.Destroy(c);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.Destroy(go.GetComponent<Collider>());
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.material.color = IcicleKit.Ice;
            }
            return go;
        }

        public override void OnEnter()
        {
            base.OnEnter();
            interval = 0.12f / Mathf.Max(1f, attackSpeedStat);
            muzzle = FindModelChild("MuzzleRight") ?? FindModelChild("MuzzleLeft");
            StartAimMode(1f, false);
            Plugin.Log.LogInfo("Icepicks started (authority=" + isAuthority + ", interval=" + interval + ")");
        }

        void Place(int slot, GameObject go, float frac)
        {
            if (!go) return;
            Vector3 basePos = muzzle ? muzzle.position : characterBody.corePosition + Vector3.up;
            Vector3 right = transform.right, up = Vector3.up;
            Vector3 off = slot == 0 ? Vector3.zero : slot == 1 ? (up * 0.18f - right * 0.14f) : (up * 0.18f + right * 0.14f);
            var ray = GetAimRay();
            go.transform.position = basePos + off + ray.direction * 0.3f;
            go.transform.rotation = Util.QuaternionSafeLookRotation(ray.direction);
            go.transform.localScale = Vector3.one * Mathf.Max(0.01f, 0.35f * frac);
        }

        bool loggedErr;
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            try { Tick(); }
            catch (System.Exception e)
            {
                if (!loggedErr) { loggedErr = true; Plugin.Log.LogError("Icepicks tick failed: " + e); }
                if (isAuthority) outer.SetNextStateToMain();
            }
        }

        void Tick()
        {
            float T = fixedAge / interval;
            bool held = isAuthority ? (inputBank && inputBank.skill1.down) : true;
            if (isAuthority && !held && births.Count > 0 && (T - births[0]) < Slots) { outer.SetNextStateToMain(); return; }
            if (isAuthority && !held && births.Count == 0) { outer.SetNextStateToMain(); return; }
            StartAimMode(0.5f, false);

            // a new spear starts forming every interval while fewer than 3 are forming
            while (births.Count < Slots && nextBirth <= T) { births.Add(nextBirth); spears.Add(MakeSpear()); nextBirth += 1f; }

            // fire the oldest spear when it is fully formed
            if (births.Count > 0 && (T - births[0]) >= Slots && held)
            {
                if (isAuthority) Fire();
                births.RemoveAt(0);
                if (spears[0]) Object.Destroy(spears[0]);
                spears.RemoveAt(0);
                if (nextBirth < T) nextBirth = T;
            }
            for (int i = 0; i < births.Count; i++) Place(i, spears[i], Mathf.Clamp01((T - births[i]) / Slots));
        }

        void Fire()
        {
            var r = GetAimRay();
            Vector3 origin = muzzle ? muzzle.position : r.origin;
            TryPlay(new[] { "Gesture, Additive" }, new[] { "FireGauntlet", "Cast" }, 0.15f);
            new BulletAttack
            {
                owner = gameObject, weapon = gameObject, origin = r.origin, aimVector = r.direction, muzzleName = "MuzzleRight",
                damage = damageStat * 0.35f, force = 40f, procCoefficient = 0.3f, maxDistance = 55f, radius = 0.25f, isCrit = RollCrit(),
                stopperMask = LayerIndex.world.mask, hitMask = LayerIndex.entityPrecise.mask | LayerIndex.world.mask,
                damageType = DamageType.SlowOnHit, minSpread = 0f, maxSpread = 0.6f,
                falloffModel = BulletAttack.FalloffModel.None,
                tracerEffectPrefab = IcicleKit.Tracer ?? Plugin.Load<GameObject>("RoR2/Base/Commando/TracerCommandoDefault.prefab"),
                hitEffectPrefab = Plugin.Load<GameObject>("RoR2/Base/Commando/HitsparkCommando.prefab")
            }.Fire();
        }

        public override void OnExit()
        {
            foreach (var s in spears) if (s) Object.Destroy(s);
            spears.Clear();
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }
}
