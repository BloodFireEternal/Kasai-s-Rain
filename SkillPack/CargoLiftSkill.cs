using EntityStates;
using RoR2;
using RoR2.Projectile;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    public static class CargoLiftSkill
    {
        public static GameObject Projectile;

        public static void Register()
        {
            // Clone the Loader's pylon projectile so the model is reused; swap its behaviour for the tether.
            var pylon = LegacyResourcesAPI.Load<GameObject>("Prefabs/Projectiles/LoaderPylon");
            Projectile = PrefabAPI_Clone(pylon, "CargoLiftMagnet");
            Projectile.AddComponent<CargoLiftTether>();
            R2API.ContentAddition.AddProjectile(Projectile);

            var def = Plugin.MakeSkill("LoaderCargoLift", typeof(CargoLiftThrow), "Weapon", 18f,
                "Cargo Lift",
                "Throw a floating magnet that locks onto one large, mobile enemy and drags it in with a " +
                "lightning tether dealing <style=cIsDamage>60% damage</style> every 0.25s for 8s.");
            Plugin.AddVariant("Prefabs/CharacterBodies/LoaderBody", sl => sl.special, def);
        }

        static GameObject PrefabAPI_Clone(GameObject src, string name) => R2API.PrefabAPI.InstantiateClone(src, name);
    }

    public class CargoLiftThrow : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                var ray = GetAimRay();
                ProjectileManager.instance.FireProjectile(CargoLiftSkill.Projectile, ray.origin, Util.QuaternionSafeLookRotation(ray.direction),
                    gameObject, damageStat * 0.6f, 0f, Util.CheckRoll(critStat, characterBody.master));
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // Lives on the projectile: floats, picks one target, then tethers + pulls it every tick.
    public class CargoLiftTether : MonoBehaviour
    {
        const float Duration = 8f, Tick = 0.25f, Range = 40f, PullSpeed = 14f;
        HurtBox target; float age, nextTick; ProjectileController pc; ProjectileDamage pd;

        void Start() { pc = GetComponent<ProjectileController>(); pd = GetComponent<ProjectileDamage>();
                       var rb = GetComponent<Rigidbody>(); if (rb) { rb.useGravity = false; rb.velocity = Vector3.zero; } }

        void FixedUpdate()
        {
            if (!NetworkServer.active) return;
            age += Time.fixedDeltaTime;
            if (age > Duration) { Destroy(gameObject); return; }
            if (!target) { target = Acquire(); if (!target) return; }

            var hc = target.healthComponent;
            if (!hc || !hc.alive) { Destroy(gameObject); return; }

            // Pull: use the CharacterMotor/Rigidbody of the target toward the magnet.
            var body = hc.body; var dir = (transform.position - body.corePosition);
            if (dir.magnitude > 3f)
            {
                var motor = body.characterMotor;
                if (motor) motor.velocity = dir.normalized * PullSpeed;
                else if (body.rigidbody) body.rigidbody.velocity = dir.normalized * PullSpeed;
            }

            if (age >= nextTick)
            {
                nextTick = age + Tick;
                hc.TakeDamage(new DamageInfo { attacker = pc.owner, inflictor = gameObject, damage = pd.damage,
                    crit = pd.crit, position = body.corePosition, damageType = DamageType.Generic,
                    damageColorIndex = DamageColorIndex.Default, procCoefficient = 0.2f });
                EffectManager.SpawnEffect(LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/ImpactEffects/LightningStrikeImpact"),
                    new EffectData { origin = body.corePosition }, true);
            }
        }

        // One large (Golem-and-up hull), non-stationary enemy. Skips turrets/immobile bodies.
        HurtBox Acquire()
        {
            var team = pc.owner ? pc.owner.GetComponent<TeamComponent>().teamIndex : TeamIndex.Player;
            var search = new BullseyeSearch { searchOrigin = transform.position, maxDistanceFilter = Range,
                teamMaskFilter = TeamMask.GetEnemyTeams(team), sortMode = BullseyeSearch.SortMode.Distance,
                filterByLoS = false };
            search.RefreshCandidates(); search.FilterOutGameObject(pc.owner);
            foreach (var hb in search.GetResults())
            {
                var b = hb.healthComponent ? hb.healthComponent.body : null;
                if (!b) continue;
                bool large = b.hullClassification != HullClassification.Human;   // Golem or BeastBreed
                bool mobile = b.characterMotor || (b.rigidbody && !b.rigidbody.isKinematic);
                if (large && mobile) return hb;
            }
            return null;
        }
    }
}
