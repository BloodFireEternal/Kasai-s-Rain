using EntityStates;
using R2API;
using RoR2;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Captain beacon option. Reuses the base game's Hacking Beacon supply-drop pod (model, drop, landing),
    // swapping what it does once landed: it digs up 2 normal-priced chests from the ground.
    public static class MiningPodSkill
    {
        public static SkillDef Def;
        public static GameObject PodPrefab;

        public const int Chests = 2;
        public const float BaseDigTime = 10f;      // PLACEHOLDER seconds for a small chest (25 cost); pricier chests scale up, like hacking
        public static float Radius = 10f;          // beacon radius per the RoR2 wiki; overwritten with the game's own value when it can be read
        public const float SlowPerEnemy = 0.15f;
        public const float MinSpeed = 0.15f;

        static readonly string[] ChestCards = {
            "RoR2/Base/Chest1/iscChest1.asset", "RoR2/Base/Chest2/iscChest2.asset",
            "RoR2/Base/CategoryChest/iscCategoryChestDamage.asset", "RoR2/Base/CategoryChest/iscCategoryChestHealing.asset",
            "RoR2/Base/CategoryChest/iscCategoryChestUtility.asset" };

        public static void Register()
        {
            var captain = Plugin.LoadBody("Prefabs/CharacterBodies/CaptainBody");
            if (!captain) { Plugin.Log.LogError("CaptainBody not found, Mining Pod not added."); return; }

            // The beacon slots are the GenericSkills whose family holds the existing CallSupplyDrop* skills.
            var slots = new List<GenericSkill>();
            SkillDef template = null;
            foreach (var gs in captain.GetComponents<GenericSkill>())
                foreach (var v in gs.skillFamily.variants)
                    if (v.skillDef && v.skillDef.activationState.stateType != null
                        && v.skillDef.activationState.stateType.Name.StartsWith("CallSupplyDrop"))
                    { slots.Add(gs); template = template ?? v.skillDef; break; }
            if (slots.Count == 0) { Plugin.Log.LogError("Captain beacon slots not found, Mining Pod not added."); return; }

            Def = Plugin.MakeSkill("CaptainMiningPod", typeof(CallMiningPod), template.activationStateMachineName, 60f,
                "Beacon: Mining Pod",
                "Call down a pod that <style=cIsUtility>digs up 2 chests</style>, one after the other, at normal price. " +
                "Digging <style=cIsDamage>slows with every nearby enemy</style>.");
            Def.icon = Plugin.IconOf("RoR2/Base/Captain/CallSupplyDropHacking.asset") ?? template.icon;   // reuse an existing beacon icon
            Def.isCombatSkill = false;
            foreach (var gs in slots) Plugin.AddVariant(captain, gs, Def);

            ReadHackingRadius();
            BuildPod();
        }

        // Use the stock Hacking Beacon's range for both chest placement and the enemy slowdown.
        static void ReadHackingRadius()
        {
            var t = typeof(EntityStates.Captain.Weapon.CallSupplyDropBase).Assembly.GetType("EntityStates.CaptainSupplyDrop.HackingMainState");
            if (t == null) { Plugin.Log.LogWarning("Hacking Beacon state not found, using a " + Radius + "m placeholder range."); return; }
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                if (f.FieldType == typeof(float) && f.Name.ToLower().Contains("radius"))
                { Radius = (float)f.GetValue(null); Plugin.Log.LogInfo("Mining Pod range read from " + f.Name + ": " + Radius + "m"); return; }
            Plugin.Log.LogWarning("Hacking Beacon range field not found, using a " + Radius + "m placeholder range.");
        }

        static void BuildPod()
        {
            var src = Plugin.Load<GameObject>("RoR2/Base/Captain/CaptainSupplyDrop, Hacking.prefab");
            if (!src) { Plugin.Log.LogError("Hacking Beacon pod prefab not found, Mining Pod has no pod."); return; }

            PodPrefab = PrefabAPI.InstantiateClone(src, "MiningPod", true);

            // Keep the pod's own drop/landing states; replace only what it does once it has landed.
            foreach (var esm in PodPrefab.GetComponents<EntityStateMachine>())
                if (esm.mainStateType.stateType != null && esm.mainStateType.stateType.Name.Contains("Hacking"))
                    esm.mainStateType = new SerializableEntityStateType(typeof(PodDigState));
            ContentAddition.AddEntityState(typeof(PodDigState), out _);
        }

        public static SpawnCard PickCard() => Plugin.Load<SpawnCard>(ChestCards[Random.Range(0, ChestCards.Length)]);

        // Dig time scales with the chest's base cost, like the Hacking Beacon's speed does.
        public static float DigTime(SpawnCard card) => card ? BaseDigTime * Mathf.Max(1f, card.directorCreditCost / 25f) : BaseDigTime;

        public static GameObject SpawnChest(Transform around, SpawnCard card)
        {
            if (!card) return null;
            var req = new DirectorSpawnRequest(card,
                new DirectorPlacementRule { placementMode = DirectorPlacementRule.PlacementMode.Approximate,
                                            minDistance = 3f, maxDistance = Radius * 0.9f, spawnOnTarget = around },
                RoR2Application.rng);
            req.onSpawnedServer = result =>
            {
                // Normal price: set the money cost the way the director would.
                var pi = result.spawnedInstance ? result.spawnedInstance.GetComponent<PurchaseInteraction>() : null;
                if (pi && pi.costType == CostTypeIndex.Money)
                    pi.Networkcost = Run.instance.GetDifficultyScaledCost(pi.cost);
            };
            return DirectorCore.instance.TrySpawnObject(req);
        }
    }

    // Reuses the stock beacon-call state; only the pod it drops is different.
    public class CallMiningPod : EntityStates.Captain.Weapon.CallSupplyDropBase
    {
        public override void OnEnter()
        {
            // The stock Hacking state carries the configured effects/sounds; copy any that this subclass lacks,
            // and swap in the Mining Pod prefab only for the duration of the base call.
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.FlattenHierarchy;
            var hack = typeof(EntityStates.Captain.Weapon.CallSupplyDropBase).Assembly.GetType("EntityStates.Captain.Weapon.CallSupplyDropHacking");
            var baseType = typeof(EntityStates.Captain.Weapon.CallSupplyDropBase);
            System.Reflection.FieldInfo podField = null; object podOld = null;
            if (hack != null)
                foreach (var tf in hack.GetFields(F))
                {
                    var bf = baseType.GetField(tf.Name, F);
                    if (bf == null || !typeof(Object).IsAssignableFrom(bf.FieldType) && bf.FieldType != typeof(string)) continue;
                    object src = tf.IsStatic ? tf.GetValue(null) : null;
                    if (src == null) continue;
                    object cur = bf.GetValue(bf.IsStatic ? null : this);
                    if (bf.Name == "supplyDropPrefab") { podField = bf; podOld = cur; continue; }
                    if (cur == null || (cur is Object o && !o)) bf.SetValue(bf.IsStatic ? null : this, src);
                }
            if (podField == null) podField = baseType.GetField("supplyDropPrefab", F);
            if (podField != null) { podOld = podField.GetValue(podField.IsStatic ? null : this); podField.SetValue(podField.IsStatic ? null : this, MiningPodSkill.PodPrefab); }
            else supplyDropPrefab = MiningPodSkill.PodPrefab;
            base.OnEnter();
            if (podField != null && podField.IsStatic) podField.SetValue(null, podOld);   // never leave the stock beacons pointing at our pod
        }
    }

    // Server-side: digs 2 chests one after the other. Digging slows for each enemy near the pod.
    public class PodDigState : BaseState
    {
        float progress;      // seconds of full-speed digging done on the current chest
        int dug;
        SpawnCard current;   // the chest being dug up now, chosen up front so its cost sets the dig time

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!NetworkServer.active) return;

            if (!current) current = MiningPodSkill.PickCard();
            progress += Time.fixedDeltaTime * DigSpeed();
            if (progress >= MiningPodSkill.DigTime(current))
            {
                progress = 0f;
                MiningPodSkill.SpawnChest(transform, current);
                current = null;
                if (++dug >= MiningPodSkill.Chests) Destroy(gameObject);   // pod is spent
            }
        }

        // 1 / (1 + 0.15 x enemies inside the pod range), elites and bosses count double, never below 15%.
        float DigSpeed()
        {
            float n = 0f;
            float r2 = MiningPodSkill.Radius * MiningPodSkill.Radius;
            foreach (var team in new[] { TeamIndex.Monster, TeamIndex.Void, TeamIndex.Lunar })
                foreach (var tc in TeamComponent.GetTeamMembers(team))
                {
                    if ((tc.transform.position - transform.position).sqrMagnitude > r2) continue;
                    var b = tc.body;
                    if (!b || !b.healthComponent || !b.healthComponent.alive) continue;
                    n += (b.isElite || b.isBoss) ? 2f : 1f;
                }
            return Mathf.Max(MiningPodSkill.MinSpeed, 1f / (1f + MiningPodSkill.SlowPerEnemy * n));
        }
    }
}
