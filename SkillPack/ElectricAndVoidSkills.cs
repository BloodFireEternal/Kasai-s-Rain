// UNTESTED SCAFFOLD, same caveats as the other files (written from memory, no compiler available).
using EntityStates;
using RoR2;
using RoR2.Orbs;
using RoR2.Projectile;
using UnityEngine;
using UnityEngine.Networking;
using System.Collections.Generic;

namespace SkillPack
{
    public static class ElectricAndVoidSkills
    {
        const string BolTBody = "Prefabs/CharacterBodies/ToolbotBody";       // MUL-T
        const string MagnitudeBody = "Prefabs/CharacterBodies/MageBody";      // Artificer
        const string ExplosiveBoltBody = "Prefabs/CharacterBodies/HuntressBody";
        public static GameObject BoltProjectile, XiBoltProjectile;

        public static void Register()
        {
            // Expunge replaces the Void Fiend's Corrupt form (its special) with a non-lethal void explosion.
            var expunge = Plugin.MakeSkill("VoidExpunge", typeof(ExpungeState), "Weapon", 12f, "Expunge",
                "Replaces the Corrupted form. Detonate a <style=cIsDamage>void explosion</style> around you " +
                "for <style=cIsDamage>800% damage</style>. It does not instantly kill.");
            Plugin.AddVariant("Prefabs/CharacterBodies/VoidSurvivorBody", sl => sl.special, expunge);

            var bolt = Plugin.MakeSkill("ElectricBolT", typeof(BolTState), "Weapon", 6f, "Bol-T",
                "Hold to charge a shock beam. Chains up to <style=cIsDamage>5 targets per 20% charge</style> " +
                "for <style=cIsDamage>300% damage</style> each. Mid range.");
            Plugin.AddVariant(BolTBody, sl => sl.secondary, bolt);

            var mag = Plugin.MakeSkill("ElectricMagnitude", typeof(MagnitudeState), "Weapon", 25f, "Magnitude",
                "Hold to pull the electricity apart. At full charge a bolt strikes a random enemy from the sky " +
                "for <style=cIsDamage>2500% damage</style> in a large area.");
            Plugin.AddVariant(MagnitudeBody, sl => sl.special, mag);

            // Placeholder projectile: clone Artificer's firebolt and make it explode on impact.
            BoltProjectile = R2API.PrefabAPI.InstantiateClone(
                LegacyResourcesAPI.Load<GameObject>("Prefabs/Projectiles/MageFirebolt"), "HuntressExplosiveBolt");
            var boom = BoltProjectile.GetComponent<ProjectileImpactExplosion>() ?? BoltProjectile.AddComponent<ProjectileImpactExplosion>();
            boom.blastRadius = 9f; boom.blastDamageCoefficient = 1f; boom.destroyOnEnemy = true; boom.destroyOnWorld = true;
            boom.falloffModel = BlastAttack.FalloffModel.None;
            R2API.ContentAddition.AddProjectile(BoltProjectile);

            var eb = Plugin.MakeSkill("HuntressExplosiveBolt", typeof(ExplosiveBoltState), "Weapon", 3f, "Explosive Bolt",
                "Fire a bolt that detonates on impact for <style=cIsDamage>450% damage</style> in an area. Holds 3 charges.", stock: 3);
            Plugin.AddVariant(ExplosiveBoltBody, sl => sl.secondary, eb);

            // Artificer: Xi Bolt (primary) and Xi Beam (special). Details were not specified, so these are placeholders.
            XiBoltProjectile = R2API.PrefabAPI.InstantiateClone(
                LegacyResourcesAPI.Load<GameObject>("Prefabs/Projectiles/MageLightningboltBasic"), "XiBolt");
            R2API.ContentAddition.AddProjectile(XiBoltProjectile);
            var xb = Plugin.MakeSkill("MageXiBolt", typeof(XiBoltState), "Weapon", 0f, "Xi Bolt",
                "Fire a fast energy bolt for <style=cIsDamage>220% damage</style>.");
            Plugin.AddVariant(MagnitudeBody, sl => sl.primary, xb);
            MiningPodSkill.Register();
            OrbitalBarrageSkill.Register();
            var xbar = Plugin.MakeSkill("MageXiBarrier", typeof(XiBarrierState), "Weapon", 8f, "Xi Barrier",
                "Generate a temporary <style=cIsHealing>barrier</style> equal to 40% of your max health.");
            Plugin.AddVariant(MagnitudeBody, sl => sl.secondary, xbar);
            var xbeam = Plugin.MakeSkill("MageXiBeam", typeof(XiBeamState), "Weapon", 10f, "Xi Beam",
                "Hold to channel a beam for <style=cIsDamage>150% damage</style> every 0.1s, up to 4s.");
            Plugin.AddVariant(MagnitudeBody, sl => sl.special, xbeam);
        }
    }

    // ---- Expunge -----------------------------------------------------------------------------
    public class ExpungeState : BaseState
    {
        const float Radius = 18f, Coeff = 8f;
        public override void OnEnter()
        {
            base.OnEnter();
            // TODO: drain/require the corruption meter via the body's VoidSurvivorController (API not checked).
            if (NetworkServer.active)
            {
                new BlastAttack { attacker = gameObject, inflictor = gameObject, teamIndex = GetTeam(),
                    position = characterBody.corePosition, radius = Radius, baseDamage = damageStat * Coeff,
                    crit = RollCrit(), procCoefficient = 1f, falloffModel = BlastAttack.FalloffModel.None,
                    damageType = DamageType.Generic,   // deliberately NOT DamageType.VoidDeath (the instant kill)
                    baseForce = 1500f }.Fire();
                // TODO: swap for a purple void explosion effect once the Reaver one is located.
                EffectManager.SpawnEffect(LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/ExplosionVFX"),
                    new EffectData { origin = characterBody.corePosition, scale = Radius }, true);
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // ---- Bol-T -------------------------------------------------------------------------------
    public class BolTState : BaseSkillState
    {
        const float ChargeTime = 2f, Range = 35f, ChainRange = 18f, Coeff = 3f;

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            float charge = Mathf.Clamp01(fixedAge / ChargeTime);
            // TODO: show the charge on the crosshair / a growing electric effect at the hand.
            if (!isAuthority) return;
            if (!inputBank.skill2.down || charge >= 1f) { Fire(charge); outer.SetNextStateToMain(); }
        }

        void Fire(float charge)
        {
            int tiers = Mathf.Max(1, Mathf.FloorToInt(charge / 0.2f));   // 1..5 steps of 20%
            int targets = 5 * tiers;                                      // 5, 10, 15, 20, 25
            var ray = GetAimRay();
            var search = new BullseyeSearch { searchOrigin = ray.origin, searchDirection = ray.direction,
                maxDistanceFilter = Range, maxAngleFilter = 12f, teamMaskFilter = TeamMask.GetEnemyTeams(GetTeam()),
                sortMode = BullseyeSearch.SortMode.DistanceAndAngle, filterByLoS = true };
            search.RefreshCandidates(); search.FilterOutGameObject(gameObject);
            var first = search.GetResults().FirstOrDefault_();
            if (first == null) return;                                    // TODO: whiff effect + refund

            OrbManager.instance.AddOrb(new LightningOrb
            {
                origin = ray.origin, target = first, attacker = gameObject, teamIndex = GetTeam(),
                damageValue = damageStat * Coeff, isCrit = RollCrit(), procCoefficient = 0.5f,
                bouncesRemaining = targets - 1, range = ChainRange, targetsToFindPerBounce = 1,
                lightningType = LightningOrb.LightningType.Loader, damageColorIndex = DamageColorIndex.Default,
                bouncedObjects = new List<HealthComponent>()
            });
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    static class Ext
    {
        public static T FirstOrDefault_<T>(this IEnumerable<T> e) where T : class
        { foreach (var x in e) return x; return null; }
    }

    // ---- Magnitude ---------------------------------------------------------------------------
    public class MagnitudeState : BaseSkillState
    {
        const float ChargeTime = 3f, Radius = 14f, Coeff = 25f, SearchRange = 80f;
        bool fired;

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            // TODO: visual: electric ball between the hands that is pulled apart as charge rises.
            if (!isAuthority) return;
            if (!inputBank.skill4.down) { outer.SetNextStateToMain(); return; }   // released early: cancelled
            if (!fired && fixedAge >= ChargeTime) { fired = true; CallBolt(); outer.SetNextStateToMain(); }
        }

        void CallBolt()
        {
            var search = new BullseyeSearch { searchOrigin = characterBody.corePosition, maxDistanceFilter = SearchRange,
                teamMaskFilter = TeamMask.GetEnemyTeams(GetTeam()), sortMode = BullseyeSearch.SortMode.Distance,
                filterByLoS = false };
            search.RefreshCandidates(); search.FilterOutGameObject(gameObject);
            var list = new List<HurtBox>(search.GetResults());
            if (list.Count == 0) return;
            var pos = list[Random.Range(0, list.Count)].healthComponent.body.corePosition;
            if (!NetworkServer.active) { Util.PlaySound("Play_item_proc_chain_lightning", gameObject); return; }
            new BlastAttack { attacker = gameObject, inflictor = gameObject, teamIndex = GetTeam(),
                position = pos, radius = Radius, baseDamage = damageStat * Coeff, crit = RollCrit(),
                procCoefficient = 1f, falloffModel = BlastAttack.FalloffModel.None,
                damageType = DamageType.Generic, baseForce = 3000f }.Fire();
            EffectManager.SpawnEffect(LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/LightningStrikeImpact"),
                new EffectData { origin = pos, scale = Radius }, true);
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}

namespace SkillPack
{
    public class ExplosiveBoltState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                var ray = GetAimRay();
                ProjectileManager.instance.FireProjectile(ElectricAndVoidSkills.BoltProjectile, ray.origin,
                    Util.QuaternionSafeLookRotation(ray.direction), gameObject, damageStat * 4.5f, 600f, RollCrit());
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}

namespace SkillPack
{
    public class XiBoltState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                var ray = GetAimRay();
                ProjectileManager.instance.FireProjectile(ElectricAndVoidSkills.XiBoltProjectile, ray.origin,
                    Util.QuaternionSafeLookRotation(ray.direction), gameObject, damageStat * 2.2f, 0f, RollCrit());
            }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (fixedAge >= 0.35f / attackSpeedStat && isAuthority) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public class XiBeamState : BaseSkillState
    {
        const float MaxTime = 4f, Tick = 0.1f, Range = 45f, Coeff = 1.5f;
        float nextTick;
        public override void FixedUpdate()
        {
            base.FixedUpdate();
            // TODO: continuous beam VFX from the hands to the hit point.
            if (!isAuthority) return;
            if (!inputBank.skill4.down || fixedAge >= MaxTime) { outer.SetNextStateToMain(); return; }
            if (fixedAge >= nextTick)
            {
                nextTick = fixedAge + Tick;
                var ray = GetAimRay();
                new BulletAttack { owner = gameObject, weapon = gameObject, origin = ray.origin, aimVector = ray.direction,
                    maxDistance = Range, damage = damageStat * Coeff, isCrit = RollCrit(), procCoefficient = 0.3f,
                    falloffModel = BulletAttack.FalloffModel.None, radius = 0.6f, smartCollision = true,
                    damageType = DamageType.Generic }.Fire();
            }
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}

namespace SkillPack
{
    public class XiBarrierState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (NetworkServer.active)
            {
                characterBody.healthComponent.AddBarrier(characterBody.maxHealth * 0.4f);
                // TODO: shield VFX / sound around the player.
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }
}
