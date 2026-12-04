using EntityStates;
using RoR2;
using RoR2.Skills;
using UnityEngine;

namespace SkillPack
{
    // MUL-T secondary alt "Off-hand": fires the other (misc) weapon from the second primary slot as a secondary.
    public static class OffhandKit
    {
        public static void Register()
        {
            var def = Kit.Reg("RoR2/Base/Toolbot/ToolbotBody.prefab", "secondary", "ToolbotOffhand", "Off-hand",
                "Use your <style=cIsUtility>off-hand weapon</style> (the other tool you have equipped) as your secondary.",
                typeof(OffhandState), 0f, "RoR2/Base/Toolbot/ToolbotBodyFireNailgun.asset", "Weapon", true, false);
            Kit.Try("Offhand machine", () =>
            {
                // its own state machine, so the off-hand and the primary can be used at the same time
                var body = Plugin.Load<GameObject>("RoR2/Base/Toolbot/ToolbotBody.prefab");
                if (!body || def == null) return;
                string chosen = null;
                foreach (var m in body.GetComponents<EntityStateMachine>()) { Plugin.Log.LogInfo("MUL-T machine: " + m.customName); if (m.customName == "Weapon2") chosen = "Weapon2"; }
                if (chosen == null)
                {
                    var esm = body.AddComponent<EntityStateMachine>();
                    esm.customName = "OffhandWeapon";
                    esm.initialStateType = new SerializableEntityStateType(typeof(Idle));
                    esm.mainStateType = new SerializableEntityStateType(typeof(Idle));
                    var nsm = body.GetComponent<NetworkStateMachine>();
                    if (nsm)
                    {
                        var arr = new EntityStateMachine[nsm.stateMachines.Length + 1];
                        nsm.stateMachines.CopyTo(arr, 0); arr[arr.Length - 1] = esm; nsm.stateMachines = arr;
                    }
                    chosen = "OffhandWeapon";
                }
                def.activationStateMachineName = chosen;
                Plugin.Log.LogInfo("Off-hand runs on machine " + chosen);
            });
            Kit.Try("Offhand icon", () =>
            {
                var sw = Plugin.IconOf("RoR2/Base/Toolbot/ToolbotBodySwap.asset");
                if (def != null && sw) { def.icon = sw; return; }
                if (def == null || def.icon) return;
                foreach (var k in new[] { "RoR2/Base/Toolbot/ToolbotBodyFireSpear.asset", "RoR2/Base/Toolbot/ToolbotBodyFireGrenadeLauncher.asset", "RoR2/Base/Toolbot/ToolbotBodyToolbotDash.asset" })
                { var ic = Plugin.IconOf(k); if (ic) { def.icon = ic; break; } }
            });
        }
    }

    public class OffhandState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            if (!isAuthority) return;
            GenericSkill off = null;
            foreach (var g in characterBody.GetComponents<GenericSkill>())
            {
                Plugin.Log.LogInfo("MUL-T slot: " + g.skillName + " = " + (g.skillDef ? g.skillDef.skillName : "none"));
                if (g == skillLocator.primary || g == skillLocator.secondary || g == skillLocator.utility || g == skillLocator.special) continue;
                if (g.skillDef && g.skillDef.activationState.stateType != null && off == null) off = g;
            }
            if (off == null) { Plugin.Log.LogWarning("Off-hand: no second weapon slot found."); if (activatorSkillSlot) activatorSkillSlot.AddOneStock(); outer.SetNextStateToMain(); return; }
            var st = EntityStateCatalog.InstantiateState(off.skillDef.activationState.stateType);
            if (st is BaseSkillState bs) bs.activatorSkillSlot = off;
            // fire it from the right arm, as the second tool arm of a dual wield
            try
            {
                foreach (var it in st.GetType().GetInterfaces())
                {
                    if (it.Name != "IToolbotPrimarySkillState") continue;
                    foreach (var p in it.GetProperties())
                    {
                        if (!p.CanWrite) continue;
                        if (p.Name == "isInDualWield") p.SetValue(st, true, null);
                        else if (p.Name == "muzzleName") p.SetValue(st, "MuzzleRight", null);
                        else if (p.Name == "currentHand" && p.PropertyType.IsEnum)
                            foreach (var n in System.Enum.GetNames(p.PropertyType)) if (n.ToLower().Contains("right")) p.SetValue(st, System.Enum.Parse(p.PropertyType, n), null);
                    }
                    Plugin.Log.LogInfo("Off-hand: set right-arm dual wield on " + st.GetType().Name);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Off-hand arm: " + e.Message); }
            outer.SetNextState(st);
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
