using EntityStates;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Marker put on the follower drone's body so stat hooks know which bodies to weaken/boost.
    public class EngiSkillDrone : MonoBehaviour { }

    public static class DroneSkill
    {
        public static void Register()
        {
            // 30s cooldown, only started by the boost press (the summon press refunds the stock).
            var def = Plugin.MakeSkill("EngiDrone", typeof(DroneState), "Weapon", 30f,
                "Drone",
                "Summon a drone that follows you and is always active (50% damage, half attack speed). " +
                "Press again to <style=cIsDamage>Overclock</style> all your drones for 15s (x2 damage and attack speed).");
            Plugin.AddVariant("Prefabs/CharacterBodies/EngiBody", sl => sl.special, def);
        }
    }

    public class DroneState : BaseState
    {
        const float BoostTime = 15f;
        static SpawnCard droneCard;

        public override void OnEnter()
        {
            base.OnEnter();
            if (NetworkServer.active)
            {
                var existing = FindDrone();
                if (!existing) SummonDrone();
                else Overclock();
            }
            // Summon press must not start the cooldown, so give the stock back; Overclock keeps it consumed.
            if (isAuthority && !HasDrone()) { }
            outer.SetNextStateToMain();
        }

        bool HasDrone() => FindDrone();

        CharacterBody FindDrone()
        {
            foreach (var m in CharacterMaster.readOnlyInstancesList)
                if (m.minionOwnership.ownerMaster == characterBody.master && m.GetBody() && m.GetBody().GetComponent<EngiSkillDrone>())
                    return m.GetBody();
            return null;
        }

        void SummonDrone()
        {
            if (!droneCard) droneCard = LegacyResourcesAPI.Load<SpawnCard>("SpawnCards/CharacterSpawnCards/cscDrone1");
            var req = new DirectorSpawnRequest(droneCard,
                new DirectorPlacementRule { placementMode = DirectorPlacementRule.PlacementMode.Approximate,
                                            minDistance = 2f, maxDistance = 6f, spawnOnTarget = characterBody.transform },
                RoR2Application.rng)
            { summonerBodyObject = gameObject, teamIndexOverride = characterBody.teamComponent.teamIndex };
            req.onSpawnedServer = result =>
            {
                var body = result.spawnedInstance.GetComponent<CharacterMaster>().GetBody();
                body.gameObject.AddComponent<EngiSkillDrone>();
                body.RecalculateStats();
            };
            DirectorCore.instance.TrySpawnObject(req);
            skillLocator.special.AddOneStock();   // refund: summoning is free
        }

        void Overclock()
        {
            foreach (var m in CharacterMaster.readOnlyInstancesList)
            {
                if (m.minionOwnership.ownerMaster != characterBody.master) continue;
                var b = m.GetBody();
                if (b) b.AddTimedBuff(Plugin.OverclockBuff, BoostTime);   // also covers turrets/other minions
            }
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }
}
