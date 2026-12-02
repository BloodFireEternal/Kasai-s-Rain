// UNTESTED SCAFFOLD. Written without a compiler or the game assemblies, so API names
// come from memory of RoR2 / R2API. Expect a few compile fixes on first build.
using BepInEx;
using R2API;
using RoR2;
using RoR2.Skills;
using EntityStates;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    [BepInDependency(R2API.R2API.PluginGUID)]
    [BepInDependency(R2API.RecalculateStatsAPI.PluginGUID)]
    [BepInPlugin("com.bloodfireeternal.skillpack", "SkillPack", "0.2.0")]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance;
        public static BepInEx.Logging.ManualLogSource Log => Instance.Logger;

        void Awake()
        {
            Instance = this;
            try { SwarmSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Swarm: " + e); }
            try { SeverSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Sever: " + e); }
            try { LaunchPylonSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Launch Pylon: " + e); }
            try { XiSkills.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Xi skills: " + e); }
            try { MiningPodSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Mining Pod: " + e); }
        }

        public static GameObject LoadBody(string bodyPath)
        {
            string name = bodyPath.Substring(bodyPath.LastIndexOf('/') + 1);
            GameObject g = null;
            // e.g. "HuntressBody" -> "RoR2/Base/Huntress/HuntressBody.prefab"
            if (name.EndsWith("Body"))
            {
                string addr = "RoR2/Base/" + name.Substring(0, name.Length - 4) + "/" + name + ".prefab";
                try { g = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(addr).WaitForCompletion(); } catch { }
            }
            if (!g) try { g = LegacyResourcesAPI.Load<GameObject>(bodyPath); } catch { }
            return g;
        }

        // Build a SkillDef and register it (and its entity state) with R2API.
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
            def.isCombatSkill = false;
            def.mustKeyPress = true;
            def.canceledFromSprinting = false;
            def.cancelSprintingOnActivation = false;
            def.interruptPriority = InterruptPriority.Any;
            ContentAddition.AddSkillDef(def);
            ContentAddition.AddEntityState(state, out _);
            return def;
        }

        public static void AddVariant(GameObject body, GenericSkill slot, SkillDef def)
        {
            var family = slot.skillFamily;
            var list = new List<SkillFamily.Variant>(family.variants)
            {
                new SkillFamily.Variant { skillDef = def, unlockableDef = null,
                                          viewableNode = new ViewablesCatalog.Node(def.skillNameToken, false, null) }
            };
            family.variants = list.ToArray();
        }
    }
}
