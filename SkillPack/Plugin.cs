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
    [BepInPlugin("com.bloodfireeternal.skillpack", "SkillPack", "0.6.110")]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance;
        public static BepInEx.Logging.ManualLogSource Log => Instance.Logger;

        void Awake()
        {
            Instance = this;
            try { LaunchPylonSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Launch Pylon: " + e); }
            try { XiSkills.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Xi skills: " + e); }
            try { GeoLockSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Geo-Lock: " + e); }
            try { EngiBackpackSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Backpack Sentry: " + e); }
            try { EvaporateSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Evaporate: " + e); }
            try { MiningPodSkill.Register(); }
            catch (System.Exception e) { Logger.LogError("Failed to register Mining Beacon: " + e); }

            Kit.Try("Kit", Kit.Init);
            Kit.Try("Captain skills", CaptainKit.Register);
            Kit.Try("Huntress skills", HuntressKit.Register);
            Kit.Try("Mercenary skills", MercKit.Register);
            Kit.Try("Loader Harpoon", LoaderKit.Register);
            Kit.Try("REX skills", RexKit.Register);
            Kit.Try("Winterhold", Winter.Register);
            Kit.Try("Escapist", BanditKit.Register);
            Kit.Try("Swap Protocol", OperatorKit.Register);
            Kit.Try("Sound Wave Projector", SoundWaveKit.Register);
            Kit.Try("Spew", SpewKit.Register);
            Kit.Try("Salvage", ReWireKit.Register);
            Kit.Try("Void Fiend skills", VoidKit.Register);
            Kit.Try("Burst Fire", CommandoKit.Register);
            Kit.Try("Railgunner XQR", RailgunnerKit.Register);
            Kit.Try("Icicle", IcicleKit.Register);
            Kit.Try("Requiem", RequiemKit.Register);
            Kit.Try("Silo", EngiSiloKit.Register);
            Kit.Try("Healing Turret", HealingTurretKit.Register);
            Kit.Try("Bio Beacon", BeaconAuraKit.Register);
            Kit.Try("Clap", ClapKit.Register);
            Kit.Try("Grappleboom", GrappleboomKit.Register);
            Kit.Try("Off-hand", OffhandKit.Register);
            Kit.Try("Corrupted Fuel", CorruptedFuelKit.Register);
            Icons2.Run();
        }

        // Load any asset by its real addressables key (the keys come from the game's own catalog.json).
        public static T Load<T>(string key) where T : UnityEngine.Object
        {
            try { return UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<T>(key).WaitForCompletion(); }
            catch (System.Exception e) { Log.LogError("Asset not found: " + key + " (" + e.Message + ")"); return null; }
        }

        // The icon of an existing skill def asset, so a new skill can reuse it.
        public static Sprite IconOf(string skillDefKey)
        {
            var d = Load<SkillDef>(skillDefKey);
            return d ? d.icon : null;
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


        // Reads a serialized string field from a game EntityStateConfiguration asset (e.g. an animation name), or null.
        public static string EscString(string escKey, string field)
        {
            try
            {
                var esc = Load<EntityStateConfiguration>(escKey);
                if (!esc) return null;
                object coll = esc.serializedFieldsCollection;
                var arr = coll.GetType().GetField("serializedFields").GetValue(coll) as System.Array;
                foreach (var el in arr)
                {
                    var t = el.GetType();
                    if ((string)t.GetField("fieldName").GetValue(el) != field) continue;
                    object val = t.GetField("fieldValue").GetValue(el);
                    return val.GetType().GetField("stringValue").GetValue(val) as string;
                }
            }
            catch (System.Exception e) { Log.LogWarning("EscString " + escKey + "/" + field + ": " + e.Message); }
            return null;
        }

        // A static field of a game state type (already filled in by the game), or null.
        public static T StaticOf<T>(string typeName, string field) where T : class
        {
            try
            {
                var t = typeof(EntityStates.BaseState).Assembly.GetType(typeName);
                var f = t != null ? t.GetField(field, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) : null;
                return f != null ? f.GetValue(null) as T : null;
            }
            catch { return null; }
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
