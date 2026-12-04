using EntityStates;
using RoR2;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Captain special "Biomechanical Beacon": pressing it shows two chosen beacon effects (re-rolled each stage). For a few seconds the
    // Utility key fires the first and the Special key fires the second. The same one can be used repeatedly, but only 3 uses per stage in total.
    // Each use imbues the Captain with that beacon's aura at half the stock radius and ~80% of its strength.
    public static class BeaconAuraKit
    {
        public static readonly string[] Names = { "Shock", "Healing", "Hacking", "Ammo", "Mining" };
        static readonly float[] Hues = { 0.58f, 0.33f, 0.08f, 0.14f, 0.78f };
        static readonly string[] Descs =
        {
            "Shock aura: stuns and zaps nearby enemies.", "Healing aura: heals nearby allies.", "Hacking aura: nearby purchases get steadily cheaper.",
            "Ammo aura: recharges equipment and restocks skills.", "Mining aura: digs up gold, barrels and the odd chest."
        };
        public const float Life = 20f, OfferTime = 8f;
        public const int UsesPerStage = 3;
        public static SkillDef[] Effect = new SkillDef[5];
        public static SkillDef Main;
        public static int A, B, UsesLeft = UsesPerStage;
        static GameObject offeredTo; static float offerEnd;

        public static void Register()
        {
            Main = Kit.Reg("RoR2/Base/Captain/CaptainBody.prefab", "special", "CaptainBioBeacon", "Biomechanical Beacon",
                "Show <style=cIsUtility>two beacon effects</style> (re-rolled every stage). For 8s, <style=cIsUtility>Utility</style> uses the first and <style=cIsUtility>Special</style> uses the second, " +
                "imbuing you with that beacon's aura at <style=cIsUtility>half radius</style> and <style=cIsUtility>80% strength</style>. " +
                "The same effect can be chosen repeatedly, but only <style=cIsUtility>3 times per stage</style>.",
                typeof(BeaconAuraState), 1f, "RoR2/Base/Captain/CallSupplyDropHealing.asset", "Weapon", false, true);
            Kit.Try("Bio Beacon icon", () =>
            {
                if (Main && Main.icon) Main.icon = IconKit.Map(Main.icon, c => IconKit.Hue(c, 0.14f, 1.15f));   // yellow version of the beacon special
            });
            var types = new[] { typeof(BeaconUse0), typeof(BeaconUse1), typeof(BeaconUse2), typeof(BeaconUse3), typeof(BeaconUse4) };
            var src = Plugin.IconOf("RoR2/Base/Captain/CallSupplyDropHealing.asset");
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                var d = Plugin.MakeSkill("CaptainBeacon" + Names[i], types[i], "Weapon", 0.5f, Names[i] + " Beacon", Descs[i]);
                d.isCombatSkill = false; d.mustKeyPress = true;
                if (src) d.icon = IconKit.Map(src, c => IconKit.Hue(c, Hues[k], 1.2f));
                Effect[i] = d;
            }
            Reroll();
            Stage.onStageStartGlobal += s => { UsesLeft = UsesPerStage; Reroll(); Clear(); };
            SkillOps.Add("bioBeacon", (o, a, b, f1, f2, t) =>
            {
                if (!o) return;
                var c = o.GetComponent<BeaconAura>() ?? o.AddComponent<BeaconAura>();
                c.Begin((int)f1);
            });
        }

        static void Reroll()
        {
            A = Random.Range(0, 5);
            do B = Random.Range(0, 5); while (B == A);
        }

        // Offer the two effects: Utility gets the first, Special the second.
        public static bool Offer(CharacterBody body)
        {
            if (UsesLeft <= 0 || !body || !body.skillLocator) return false;
            Clear();
            var loc = body.skillLocator;
            if (loc.utility) loc.utility.SetSkillOverride(body.gameObject, Effect[A], GenericSkill.SkillOverridePriority.Contextual);
            if (loc.special) loc.special.SetSkillOverride(body.gameObject, Effect[B], GenericSkill.SkillOverridePriority.Contextual);
            offeredTo = body.gameObject; offerEnd = Time.time + OfferTime;
            var mon = body.GetComponent<BeaconOffer>() ?? body.gameObject.AddComponent<BeaconOffer>();
            mon.enabled = true;
            Chat.AddMessage("<style=cIsUtility>Biomechanical Beacon:</style> Utility = " + Names[A] + ", Special = " + Names[B] + " (" + UsesLeft + " left this stage)");
            return true;
        }

        public static bool Pending => offeredTo && Time.time < offerEnd;
        public static float OfferEnd => offerEnd;

        public static void Clear()
        {
            if (!offeredTo) return;
            var loc = offeredTo.GetComponent<SkillLocator>();
            if (loc)
            {
                if (loc.utility) loc.utility.UnsetSkillOverride(offeredTo, Effect[A], GenericSkill.SkillOverridePriority.Contextual);
                if (loc.special) loc.special.UnsetSkillOverride(offeredTo, Effect[B], GenericSkill.SkillOverridePriority.Contextual);
            }
            offeredTo = null;
        }
    }

    // Removes the offered skills when the offer runs out.
    public class BeaconOffer : MonoBehaviour
    {
        void Update() { if (!BeaconAuraKit.Pending) { BeaconAuraKit.Clear(); enabled = false; } }
    }

    public class BeaconAuraState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority) BeaconAuraKit.Offer(characterBody);
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.2f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    public abstract class BeaconUseState : KState
    {
        protected abstract int Kind { get; }
        public override void OnEnter()
        {
            base.OnEnter();
            if (!isAuthority) return;
            if (BeaconAuraKit.UsesLeft > 0)
            {
                BeaconAuraKit.UsesLeft--;
                Op("bioBeacon", Vector3.zero, Vector3.zero, Kind, 0f);
                Chat.AddMessage("<style=cIsUtility>" + BeaconAuraKit.Names[Kind] + " Beacon</style> (" + BeaconAuraKit.UsesLeft + " left this stage)");
            }
            if (BeaconAuraKit.UsesLeft <= 0) BeaconAuraKit.Clear();   // out of uses: the two choices go away
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.2f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
    public class BeaconUse0 : BeaconUseState { protected override int Kind => 0; }
    public class BeaconUse1 : BeaconUseState { protected override int Kind => 1; }
    public class BeaconUse2 : BeaconUseState { protected override int Kind => 2; }
    public class BeaconUse3 : BeaconUseState { protected override int Kind => 3; }
    public class BeaconUse4 : BeaconUseState { protected override int Kind => 4; }

    public class BeaconAura : MonoBehaviour
    {
        int kind = -1; float left, tick;
        CharacterBody body; LineRenderer ring;
        readonly Dictionary<PurchaseInteraction, int> orig = new Dictionary<PurchaseInteraction, int>(), hackN = new Dictionary<PurchaseInteraction, int>();
        static readonly float[] Radius = { 10f, 12.5f, 10f, 10f, 12.5f };   // half of the stock beacon radii
        static readonly Color[] Col = { new Color(0.4f, 0.7f, 1f), new Color(0.4f, 1f, 0.4f), new Color(1f, 0.6f, 0.2f), new Color(1f, 0.9f, 0.3f), new Color(0.8f, 0.5f, 1f) };

        public void Begin(int k)
        {
            Restore();
            kind = k; left = BeaconAuraKit.Life; tick = 0f;
            body = GetComponent<CharacterBody>();
            if (!ring)
            {
                var go = new GameObject("BeaconRing"); go.transform.SetParent(transform, false);
                ring = go.AddComponent<LineRenderer>();
                ring.positionCount = 49; ring.loop = true; ring.useWorldSpace = false; ring.widthMultiplier = 0.15f;
                ring.material = new Material(Shader.Find("Sprites/Default"));
            }
            ring.startColor = ring.endColor = Col[k];
            float r = Radius[k];
            for (int i = 0; i < 49; i++) { float a = i / 48f * Mathf.PI * 2f; ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, -0.9f, Mathf.Sin(a) * r)); }
            ring.enabled = true;
        }

        void Restore()
        {
            foreach (var kv in orig) if (kv.Key) kv.Key.cost = kv.Value;
            orig.Clear(); hackN.Clear();
        }

        void End() { kind = -1; Restore(); if (ring) ring.enabled = false; }

        void FixedUpdate()
        {
            if (kind < 0) return;
            if (!body || !body.healthComponent || !body.healthComponent.alive) { End(); return; }
            left -= Time.fixedDeltaTime;
            if (left <= 0f) { End(); return; }
            float r = Radius[kind];
            Vector3 p = body.corePosition;
            var team = body.teamComponent.teamIndex;
            var allies = new List<CharacterBody>();
            foreach (var tc in TeamComponent.GetTeamMembers(team))
                if (tc && tc.body && tc.body.healthComponent && tc.body.healthComponent.alive && (tc.body.corePosition - p).sqrMagnitude <= r * r) allies.Add(tc.body);
            float dt = Time.fixedDeltaTime;
            tick -= dt;
            switch (kind)
            {
                case 1: // Healing: 4%/s (80% of the stock beacon)
                    foreach (var a in allies) a.healthComponent.Heal(a.healthComponent.fullCombinedHealth * 0.04f * dt, default(ProcChainMask));
                    break;
                case 0: // Shock: periodic stunning zap
                    if (tick <= 0f)
                    {
                        tick = 2f;
                        foreach (var e in Kit.Enemies(gameObject, p, r))
                        {
                            Kit.Hit(e, gameObject, body.damage * 0.8f, Vector3.zero, DamageType.Stun1s, 0.5f);
                            Kit.Fx("RoR2/Base/Common/VFX/LightningStrikeImpact.prefab", e.body.corePosition, 0.8f);
                        }
                    }
                    break;
                case 2: // Hacking: every 0.5s, purchases in range get 10% cheaper than their last price (100, 90, 81, 72.9...) until the aura ends
                    if (tick <= 0f)
                    {
                        tick = 0.5f;
                        foreach (var pi in InstanceTracker.GetInstancesList<PurchaseInteraction>())
                        {
                            if (!pi || pi.costType != CostTypeIndex.Money || !pi.available) continue;
                            if ((pi.transform.position - p).sqrMagnitude > r * r) continue;
                            if (!orig.ContainsKey(pi)) orig[pi] = pi.cost;
                            hackN[pi] = hackN.TryGetValue(pi, out var n) ? n + 1 : 1;
                            pi.cost = Mathf.Max(0, Mathf.RoundToInt(orig[pi] * Mathf.Pow(0.9f, hackN[pi])));
                        }
                    }
                    break;
                case 3: // Ammo: equipment recharge + periodic skill restock
                    foreach (var a in allies) if (a.inventory) a.inventory.DeductActiveEquipmentCooldown(0.8f * dt);
                    if (tick <= 0f) { tick = 8f; foreach (var a in allies) if (a.skillLocator) a.skillLocator.ApplyAmmoPack(); }
                    break;
                case 4: // Mining: every 0.5s dig: 5% chest, 35% barrel, 50% gold, 10% nothing
                    if (tick <= 0f)
                    {
                        tick = 0.5f;
                        float roll = Random.value;
                        Vector3 spot = p + Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * Random.Range(2.5f, r * 0.7f);
                        if (Physics.Raycast(spot + Vector3.up * 4f, Vector3.down, out var gh, 15f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) spot = gh.point;
                        if (roll < 0.05f)
                        {
                            var card = Plugin.Load<SpawnCard>("RoR2/Base/Chest1/iscChest1.asset");
                            if (card && DirectorCore.instance)
                                DirectorCore.instance.TrySpawnObject(new DirectorSpawnRequest(card, new DirectorPlacementRule { placementMode = DirectorPlacementRule.PlacementMode.Direct, position = spot },
                                    RoR2Application.rng));
                            Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", spot, 1.2f);
                        }
                        else if (roll < 0.40f)
                        {
                            var barrel = Plugin.Load<SpawnCard>("RoR2/Base/Barrel1/iscBarrel1.asset");
                            if (barrel && DirectorCore.instance)
                                DirectorCore.instance.TrySpawnObject(new DirectorSpawnRequest(barrel, new DirectorPlacementRule { placementMode = DirectorPlacementRule.PlacementMode.Direct, position = spot },
                                    RoR2Application.rng));
                            Kit.Fx("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", spot, 0.7f);
                        }
                        else if (roll < 0.90f)
                        {
                            foreach (var a in allies) if (a.master && a.isPlayerControlled) a.master.GiveMoney((uint)Mathf.Max(1, Run.instance.GetDifficultyScaledCost(2)));
                        }
                    }
                    break;
            }
        }

        void OnDestroy() { Restore(); }
    }
}
