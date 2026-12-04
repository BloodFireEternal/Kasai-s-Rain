using EntityStates;
using R2API;
using RoR2;
using UnityEngine;

namespace SkillPack
{
    // Void Fiend special alt: burn your own health for a damage and attack speed boost.
    public static class CorruptedFuelKit
    {
        public static BuffDef Buff;

        public static void Register()
        {
            Buff = Kit.NewBuff("SkillPackCorruptedFuel", new Color(0.6f, 0.25f, 0.95f), false, false);
            RecalculateStatsAPI.GetStatCoefficients += (body, args) =>
            {
                if (body && Buff && body.HasBuff(Buff)) { args.damageMultAdd += 0.15f; args.attackSpeedMultAdd += 0.15f; }
            };
            var def = Kit.Reg("RoR2/DLC1/VoidSurvivor/VoidSurvivorBody.prefab", "special", "VoidCorruptedFuel", "Corrupted Fuel",
                "Burn <style=cIsHealth>5% of your max health</style> to gain <style=cIsDamage>+15% damage</style> and <style=cIsDamage>+15% attack speed</style> for <style=cIsUtility>10 seconds</style>. This cannot kill you.",
                typeof(CorruptedFuelState), 14f, "RoR2/DLC1/VoidSurvivor/FireCorruptBeam.asset", "Weapon", false, true);
            Kit.Try("Corrupted Fuel icon", () => { if (def != null && def.icon) def.icon = IconKit.Map(def.icon, c => IconKit.Hue(c, 0.78f, 1.2f)); });
            SkillOps.Add("corruptedfuel", (o, a, b, f1, f2, t) =>
            {
                Plugin.Log.LogInfo("Corrupted Fuel op");
                var bd = o ? o.GetComponent<CharacterBody>() : null;
                if (!bd || !bd.healthComponent) return;
                bd.AddTimedBuff(Buff, 10f);
                bd.healthComponent.TakeDamage(new DamageInfo
                {
                    attacker = o, inflictor = o, damage = bd.maxHealth * 0.05f, position = bd.corePosition, force = Vector3.zero,
                    damageType = DamageType.NonLethal | DamageType.BypassArmor | DamageType.BypassBlock | DamageType.BypassOneShotProtection,
                    damageColorIndex = DamageColorIndex.Void, procCoefficient = 0f
                });
                Kit.Fx("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamImpact.prefab", bd.corePosition, 1.5f);
                Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", bd.corePosition, 1.4f);
            });
        }
    }

    public class CorruptedFuelState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Plugin.Log.LogInfo("Corrupted Fuel state entered (authority " + isAuthority + ")");
            StartAimMode(0.5f, false);
            TryPlay(new[] { "Gesture, Override", "Gesture, Additive" }, new[] { "ChargeHandBeam", "FireHandBeam" }, 0.4f);
            if (isAuthority) Op("corruptedfuel", Vector3.zero, Vector3.zero);
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
