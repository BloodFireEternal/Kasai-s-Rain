using EntityStates;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SkillPack
{
    // Huntress special "Requiem": for 15s every Huntress attack is enhanced.
    public static class RequiemKit
    {
        public static BuffDef Buff;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Dictionary<string, object> orig = new Dictionary<string, object>();

        public static bool Active(CharacterBody b) => b && Buff && b.HasBuff(Buff);

        public static void Register()
        {
            Buff = Kit.NewBuff("SkillPackRequiem", new Color(0.7f, 0.35f, 1f), false, false);
            var def = Kit.Reg("RoR2/Base/Huntress/HuntressBody.prefab", "special", "HuntressRequiem", "Requiem",
                "For <style=cIsUtility>15s</style>, <style=cIsDamage>every attack is enhanced</style>: Strafe and Flurry arrows are longer and glow brighter, Flurry fires <style=cIsDamage>3 more arrows</style> faster, " +
                "Glaive reaches <style=cIsUtility>50% further</style>, Laser Cyclone is <style=cIsUtility>twice as big and goes twice as far</style>, and Blink and Phase Blink recharge <style=cIsUtility>twice as fast</style> with <style=cIsUtility>+1 charge</style>.",
                typeof(RequiemState), 40f, "RoR2/Base/Huntress/HuntressBodyArrowRain.asset", "Weapon", false, true);
            Kit.Try("Requiem icon", () =>
            {
                var s = Plugin.IconOf("RoR2/Base/Huntress/HuntressBodyArrowRain.asset");
                if (s && def != null) def.icon = IconKit.Map(s, c => IconKit.Hue(c, 0.78f, 1.3f));
            });
            SkillOps.Add("requiem", (o, a, b, f1, f2, t) =>
            {
                var cb = o ? o.GetComponent<CharacterBody>() : null;
                if (!cb) return;
                cb.AddTimedBuff(Buff, 15f);
                Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", cb.corePosition, 1.6f);
            });
            Kit.Try("Requiem hooks", Hook);
        }

        static void Hook()
        {
            var h = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.requiem");
            var rs = typeof(CharacterBody).GetMethod("RecalculateStats", Any);
            if (rs != null) h.Patch(rs, postfix: new HarmonyLib.HarmonyMethod(typeof(RequiemKit).GetMethod(nameof(StatsPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
            var pc = typeof(ProjectileController).GetMethod("Start", Any);
            if (pc != null) h.Patch(pc, postfix: new HarmonyLib.HarmonyMethod(typeof(RequiemKit).GetMethod(nameof(ProjectilePostfix), BindingFlags.Static | BindingFlags.NonPublic)));

            // Log what the stock Huntress states look like, and enhance the ones we can.
            var asm = typeof(CharacterBody).Assembly;
            foreach (var t in asm.GetTypes())
            {
                if (t.Namespace == null || !t.Namespace.StartsWith("EntityStates.Huntress")) continue;
                var names = new List<string>();
                foreach (var f in t.GetFields(Any | BindingFlags.DeclaredOnly)) if (f.FieldType == typeof(float) || f.FieldType == typeof(int)) names.Add(f.Name);
                Plugin.Log.LogInfo("Huntress state " + t.FullName + " fields: " + string.Join(",", names));
            }
            PatchState(h, "EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow");
            PatchState(h, "EntityStates.Huntress.HuntressWeapon.FireSeekingArrow");
            PatchState(h, "EntityStates.Huntress.ThrowGlaive");
            PatchState(h, "EntityStates.Huntress.HuntressWeapon.ThrowGlaive");
        }

        static void PatchState(HarmonyLib.Harmony h, string typeName)
        {
            var t = typeof(CharacterBody).Assembly.GetType(typeName);
            var m = t != null ? t.GetMethod("OnEnter", Any | BindingFlags.DeclaredOnly) : null;
            if (m == null) { Plugin.Log.LogInfo("Requiem: no OnEnter on " + typeName); return; }
            h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(RequiemKit).GetMethod(nameof(StatePrefix), BindingFlags.Static | BindingFlags.NonPublic)));
            Plugin.Log.LogInfo("Requiem: patched " + typeName);
        }

        // Scale a numeric field of a stock state while Requiem is up (remembering its original value so it resets afterwards).
        static void Tune(object state, string field, float mul, float add, bool on)
        {
            var f = state.GetType().GetField(field, Any);
            if (f == null) return;
            string key = state.GetType().FullName + "." + field;
            object inst = f.IsStatic ? null : state;
            if (!orig.ContainsKey(key)) orig[key] = f.GetValue(inst);
            if (f.FieldType == typeof(int)) f.SetValue(inst, on ? Mathf.RoundToInt((int)orig[key] * mul + add) : (int)orig[key]);
            else if (f.FieldType == typeof(float)) f.SetValue(inst, on ? (float)orig[key] * mul + add : (float)orig[key]);
        }

        static void StatePrefix(EntityState __instance)
        {
            try
            {
                var body = __instance.outer ? __instance.outer.GetComponent<CharacterBody>() : null;
                bool on = Active(body);
                string n = __instance.GetType().Name;
                if (n == "FireFlurrySeekingArrow")
                {
                    Tune(__instance, "maxArrowCount", 1f, 3f, on);
                    Tune(__instance, "baseArrowReloadDuration", 0.5f, 0f, on);
                    Tune(__instance, "baseFireDuration", 0.6f, 0f, on);
                    Tune(__instance, "arrowReloadDuration", 0.5f, 0f, on);
                }
                else if (n == "ThrowGlaive")
                {
                    Tune(__instance, "glaiveBounceRange", 1.5f, 0f, on);
                    Tune(__instance, "maxDistance", 1.5f, 0f, on);
                    Tune(__instance, "glaiveMaxDistance", 1.5f, 0f, on);
                    Tune(__instance, "maxBounceCount", 1f, 1f, on);
                    Tune(__instance, "glaiveCount", 1f, 1f, on);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Requiem state tune: " + e.Message); }
        }

        static void StatsPostfix(CharacterBody __instance)
        {
            try
            {
                var b = __instance;
                if (!b || !Active(b) || !b.skillLocator || !b.skillLocator.utility) return;
                var u = b.skillLocator.utility;
                u.cooldownScale *= 0.5f;
                u.SetBonusStockFromBody(u.bonusStockFromBody + 1);
            }
            catch { }
        }

        // Laser Cyclone: twice the size, twice the range. Arrows and glaives glow brighter and longer.
        static void ProjectilePostfix(ProjectileController __instance)
        {
            try
            {
                var o = __instance.owner ? __instance.owner.GetComponent<CharacterBody>() : null;
                if (!Active(o)) return;
                string n = __instance.gameObject.name;
                if (n.Contains("LaserCyclone"))
                {
                    __instance.transform.localScale *= 2f;
                    foreach (var s in __instance.GetComponents<ProjectileSimple>()) s.lifetime *= 2f;
                    foreach (var d in __instance.GetComponents<DestroyOnTimer>()) d.duration *= 2f;
                }
                else if (n.Contains("Arrow") || n.Contains("Glaive"))
                {
                    var t = __instance.transform; var sc = t.localScale; t.localScale = new Vector3(sc.x * 1.1f, sc.y * 1.1f, sc.z * 1.6f);
                    foreach (var r in __instance.GetComponentsInChildren<Light>(true)) { r.intensity *= 2f; r.range *= 1.4f; }
                }
            }
            catch { }
        }
    }

    public class RequiemState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Override" }, new[] { "FireArrowRain", "FireArrow" }, 0.4f);
            if (isAuthority) Op("requiem", characterBody.corePosition, Vector3.zero);
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.35f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
