using EntityStates;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    public static class SowReapSkill
    {
        public static SkillDef Sow, Reap;

        public static void Register()
        {
            Sow = Plugin.MakeSkill("TreebotSow", typeof(SowState), "Body", 8f, "Sow",
                "Plant a seed. Use again as <style=cIsUtility>Reap</style>.");
            // Reap is only ever reached through the Sow override, so it is not added to a family.
            Reap = Plugin.MakeSkill("TreebotReap", typeof(ReapState), "Body", 0f, "Reap",
                "<style=cIsDamage>Burrow</style>: blast where you stand, return to the seed, and blast there too " +
                "for <style=cIsDamage>350% damage</style> each.");
            Plugin.AddVariant("Prefabs/CharacterBodies/TreebotBody", sl => sl.utility, Sow);
        }
    }

    public class SeedTracker : MonoBehaviour
    {
        public Vector3 position; public float expireAt; public GameObject visual;
    }

    public class SowState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            var t = gameObject.GetComponent<SeedTracker>() ?? gameObject.AddComponent<SeedTracker>();
            t.position = characterBody.footPosition;
            t.expireAt = Time.time + 10f;
            // TODO: spawn a seed visual (e.g. clone Prefabs/Projectiles/TreebotMortarSeed or a small mushroom) at t.position.
            if (isAuthority)
            {
                skillLocator.utility.AddOneStock();   // planting is free; cooldown starts when Reap ends
                skillLocator.utility.SetSkillOverride(this, SowReapSkill.Reap, GenericSkill.SkillOverridePriority.Contextual);
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }

    public class ReapState : BaseState
    {
        const float Radius = 10f, Coeff = 3.5f, BurrowTime = 0.6f;
        SeedTracker seed; bool teleported;

        public override void OnEnter()
        {
            base.OnEnter();
            seed = GetComponent<SeedTracker>();
            Blast(characterBody.footPosition);   // burrow in: damage at current location
            // TODO: play burrow-down animation / hide model (characterModel.invisibilityCount++), set invulnerable.
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!teleported && fixedAge >= BurrowTime * 0.5f)
            {
                teleported = true;
                Vector3 dest = (seed && Time.time < seed.expireAt) ? seed.position : characterBody.footPosition;
                if (NetworkServer.active) TeleportHelper.TeleportBody(characterBody, dest);
                Blast(dest);                     // burrow out: damage at the seed
            }
            if (fixedAge >= BurrowTime && isAuthority) outer.SetNextStateToMain();
        }

        void Blast(Vector3 pos)
        {
            if (!NetworkServer.active) return;
            new BlastAttack { attacker = gameObject, inflictor = gameObject, teamIndex = GetTeam(),
                position = pos, radius = Radius, baseDamage = damageStat * Coeff,
                crit = RollCrit(), procCoefficient = 1f, falloffModel = BlastAttack.FalloffModel.None,
                damageType = DamageType.Generic, baseForce = 600f }.Fire();
            EffectManager.SpawnEffect(LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/ImpactEffects/ExplosionVFX"),
                new EffectData { origin = pos, scale = Radius }, true);
        }

        public override void OnExit()
        {
            if (isAuthority)
            {
                skillLocator.utility.UnsetSkillOverride(this, SowReapSkill.Reap, GenericSkill.SkillOverridePriority.Contextual);
                skillLocator.utility.DeductStock(1);   // now Sow's cooldown starts
            }
            if (seed) Destroy(seed);
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}
