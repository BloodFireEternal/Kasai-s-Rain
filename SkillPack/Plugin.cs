// UNTESTED SCAFFOLD. Written without a compiler or the game assemblies, so API names
// come from memory of RoR2 / R2API. Expect a few compile fixes on first build.
using BepInEx;
using EntityStates;
using R2API;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using System.Collections.Generic;

namespace SkillPack
{
    [BepInDependency("com.bepis.r2api.recalculatestats", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInPlugin("com.bloodfireeternal.skillpack", "SkillPack", "0.1.0")]
    [BepInDependency(R2API.R2API.PluginGUID)]
    public class Plugin : BaseUnityPlugin
    {
        public static BuffDef OverclockBuff;

        void Awake()
        {
            OverclockBuff = ScriptableObject.CreateInstance<BuffDef>();
            OverclockBuff.name = "SkillPackOverclock";
            OverclockBuff.canStack = false;
            OverclockBuff.buffColor = new Color(1f, 0.7f, 0.2f);
            ContentAddition.AddBuffDef(OverclockBuff);

            // Drone stat changes need R2API_RecalculateStats; skip them (with a warning) if it is not installed.
            if (BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.bepis.r2api.recalculatestats"))
                StatHooks.Register();
            else
                Logger.LogWarning("R2API_RecalculateStats not installed: drone damage/attack speed changes and Overclock are disabled.");

            DroneSkill.Register();
            CargoLiftSkill.Register();
            SowReapSkill.Register();
            ElectricAndVoidSkills.Register();
        }

        // Shared helper: build a SkillDef, register it, and add it as a variant to a body's slot family.
        public static SkillDef MakeSkill(string name, System.Type state, string machine, float cooldown,
                                         string nameText, string descText, int stock = 1)
        {
            var def = ScriptableObject.CreateInstance<SkillDef>();
            def.skillName = name;
            def.skillNameToken = "SKILLPACK_" + name.ToUpper() + "_NAME";
            def.skillDescriptionToken = "SKILLPACK_" + name.ToUpper() + "_DESC";
            LanguageAPI.Add(def.skillNameToken, nameText);
            LanguageAPI.Add(def.skillDescriptionToken, descText);
            def.activationState = new SerializableEntityStateType(state);
            def.activationStateMachineName = machine;
            def.baseRechargeInterval = cooldown;
            def.baseMaxStock = stock;
            def.rechargeStock = 1;
            def.requiredStock = 1;
            def.stockToConsume = 1;
            def.isCombatSkill = true;
            def.canceledFromSprinting = false;
            def.interruptPriority = InterruptPriority.Skill;
            ContentAddition.AddSkillDef(def);
            ContentAddition.AddEntityState(state, out _);
            return def;
        }

        public static void AddVariant(string bodyPath, System.Func<SkillLocator, GenericSkill> slot, SkillDef def)
        {
            var body = LegacyResourcesAPI.Load<GameObject>(bodyPath);
            var family = slot(body.GetComponent<SkillLocator>()).skillFamily;
            var list = new List<SkillFamily.Variant>(family.variants)
            {
                new SkillFamily.Variant { skillDef = def, unlockableDef = null,
                                          viewableNode = new ViewablesCatalog.Node(def.skillNameToken, false, null) }
            };
            family.variants = list.ToArray();
        }
    }

    static class StatHooks
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void Register()
        {
            var OverclockBuff = Plugin.OverclockBuff;
            // Drones: half damage, half attack speed; Overclock doubles both back up (net 1x -> 2x of the weak base).
            RecalculateStatsAPI.GetStatCoefficients += (body, args) =>
            {
                if (!body.GetComponent<EngiSkillDrone>()) return;
                args.damageMultAdd -= 0.5f;                  // 50% damage
                args.attackSpeedMultAdd -= 0.5f;             // 50% attack speed
                if (body.HasBuff(OverclockBuff))
                {
                    args.damageMultAdd += 1.0f;              // x2 relative to the weakened base
                    args.attackSpeedMultAdd += 1.0f;
                }
            };

        }
    }
}
