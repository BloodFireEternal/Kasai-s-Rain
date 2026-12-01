// UNTESTED SCAFFOLD, same caveats as the other files.
// ASSUMPTION: Mining Pod is a Captain special. Change PodBody to move it.
using EntityStates;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    public static class MiningPodSkill
    {
        const string PodBody = "Prefabs/CharacterBodies/CaptainBody";
        public static GameObject PodPrefab;

        public static void Register()
        {
            // Stand-in pod: a clone of a small chest with its loot behaviour removed. Swap for a real pod model later.
            PodPrefab = R2API.PrefabAPI.InstantiateClone(
                LegacyResourcesAPI.Load<GameObject>("Prefabs/NetworkedObjects/Chest1"), "MiningPod");
            Object.DestroyImmediate(PodPrefab.GetComponent<ChestBehavior>());
            var buy = PodPrefab.GetComponent<PurchaseInteraction>();
            buy.cost = 0; buy.costType = CostTypeIndex.None; buy.displayNameToken = "SKILLPACK_MININGPOD_NAME";
            buy.contextToken = "SKILLPACK_MININGPOD_CONTEXT";
            PodPrefab.AddComponent<MiningPod>();
            R2API.LanguageAPI.Add("SKILLPACK_MININGPOD_NAME", "Mining Pod");
            R2API.LanguageAPI.Add("SKILLPACK_MININGPOD_CONTEXT", "Dig up a chest");
            R2API.PrefabAPI.RegisterNetworkPrefab(PodPrefab);

            var def = Plugin.MakeSkill("CaptainMiningPod", typeof(MiningPodState), "Weapon", 60f, "Mining Pod",
                "Drop a pod that can <style=cIsUtility>dig up a random chest</style> up to 2 times, then it is spent.");
            Plugin.AddVariant(PodBody, sl => sl.special, def);
        }
    }

    public class MiningPodState : BaseState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (NetworkServer.active)
            {
                var pos = characterBody.footPosition + GetAimRay().direction * 4f;
                NetworkServer.Spawn(Object.Instantiate(MiningPodSkill.PodPrefab, pos, Quaternion.identity));
            }
            outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
    }

    // On the pod. Each use digs up one random chest next to it; after 2 uses the pod removes itself.
    public class MiningPod : NetworkBehaviour
    {
        const int MaxUses = 2;
        static readonly string[] Cards = {
            "SpawnCards/InteractableSpawnCard/iscChest1", "SpawnCards/InteractableSpawnCard/iscChest2",
            "SpawnCards/InteractableSpawnCard/iscCategoryChestDamage", "SpawnCards/InteractableSpawnCard/iscCategoryChestHealing",
            "SpawnCards/InteractableSpawnCard/iscCategoryChestUtility" };
        int uses;

        void Start() { GetComponent<PurchaseInteraction>().onPurchase.AddListener(OnUse); }

        void OnUse(Interactor interactor)
        {
            if (!NetworkServer.active) return;
            var card = LegacyResourcesAPI.Load<InteractableSpawnCard>(Cards[Random.Range(0, Cards.Length)]);
            var req = new DirectorSpawnRequest(card,
                new DirectorPlacementRule { placementMode = DirectorPlacementRule.PlacementMode.Approximate,
                    minDistance = 2f, maxDistance = 5f, spawnOnTarget = transform }, RoR2Application.rng);
            DirectorCore.instance.TrySpawnObject(req);
            // TODO: dig effect/sound; decide whether dug-up chests should be free (they cost gold as written).
            if (++uses >= MaxUses) Destroy(gameObject);
            else GetComponent<PurchaseInteraction>().SetAvailable(true);
        }
    }
}
