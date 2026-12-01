// UNTESTED SCAFFOLD, same caveats as the other files.
// ASSUMPTION: Orbital Barrage is a Captain utility. Change BarrageBody / the slot to move it.
using EntityStates;
using RoR2;
using RoR2.Projectile;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    public static class OrbitalBarrageSkill
    {
        const string BarrageBody = "Prefabs/CharacterBodies/CaptainBody";
        public static GameObject ZonePrefab;
        public static readonly Color RedOrange = new Color(1f, 0.35f, 0.08f);

        public static void Register()
        {
            // Huntress Arrow Rain's indicator zone, tinted red-orange. Gameplay is driven by OrbitalBarrage below.
            ZonePrefab = R2API.PrefabAPI.InstantiateClone(
                LegacyResourcesAPI.Load<GameObject>("Prefabs/Projectiles/ArrowRain"), "OrbitalBarrageZone");
            foreach (var r in ZonePrefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m) { if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", RedOrange);
                             if (m.HasProperty("_Color")) m.SetColor("_Color", RedOrange); }
            ZonePrefab.AddComponent<OrbitalBarrage>();
            R2API.ContentAddition.AddProjectile(ZonePrefab);

            var def = Plugin.MakeSkill("CaptainOrbitalBarrage", typeof(OrbitalBarrageState), "Weapon", 20f, "Orbital Barrage",
                "Mark an area. For 5s a constant barrage of orbital bolts rains down on it, " +
                "each for <style=cIsDamage>150% damage</style>.");
            Plugin.AddVariant(BarrageBody, sl => sl.utility, def);
        }
    }

    public class OrbitalBarrageState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                var ray = GetAimRay();
                Vector3 pos = Physics.Raycast(ray, out var hit, 60f, LayerIndex.world.mask) ? hit.point : ray.origin + ray.direction * 40f;
                ProjectileManager.instance.FireProjectile(OrbitalBarrageSkill.ZonePrefab, pos, Quaternion.identity,
                    gameObject, damageStat * 1.5f, 0f, RollCrit());
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    // On the zone: while alive, drops a bolt on a random point inside it every 0.1s.
    public class OrbitalBarrage : MonoBehaviour
    {
        const float Duration = 5f, Interval = 0.1f, ZoneRadius = 12f, BoltRadius = 3f;
        float age, next; RoR2.Projectile.ProjectileController pc; RoR2.Projectile.ProjectileDamage pd;

        void Start() { pc = GetComponent<RoR2.Projectile.ProjectileController>(); pd = GetComponent<RoR2.Projectile.ProjectileDamage>(); }

        void FixedUpdate()
        {
            if (!NetworkServer.active) return;
            age += Time.fixedDeltaTime;
            if (age > Duration) { Destroy(gameObject); return; }
            if (age < next) return;
            next = age + Interval;
            var o = Random.insideUnitCircle * ZoneRadius;
            var p = transform.position + new Vector3(o.x, 0f, o.y);
            new BlastAttack { attacker = pc.owner, inflictor = gameObject, teamIndex = pc.teamFilter.teamIndex,
                position = p, radius = BoltRadius, baseDamage = pd.damage, crit = pd.crit, procCoefficient = 0.5f,
                falloffModel = BlastAttack.FalloffModel.None, damageType = DamageType.Generic, baseForce = 300f }.Fire();
            // TODO: red-orange bolt falling from the sky + impact flash (tint the effect like the zone).
            EffectManager.SpawnEffect(LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/ImpactEffects/ExplosionVFX"),
                new EffectData { origin = p, scale = BoltRadius, color = OrbitalBarrageSkill.RedOrange }, true);
        }
    }
}
