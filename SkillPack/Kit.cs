using EntityStates;
using R2API;
using R2API.Networking;
using R2API.Networking.Interfaces;
using RoR2;
using RoR2.Skills;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Shared helpers for the batch of alt skills: registration, server-side ops, effects, debuff buffs.
    public static class Kit
    {
        public static BuffDef ThornSlow, FuelDebuff;
        public static readonly Dictionary<string, SkillDef> Defs = new Dictionary<string, SkillDef>();

        public static void Init()
        {
            NetworkingAPI.RegisterMessageType<SkillOpMsg>();
            ThornSlow = NewBuff("SkillPackThornSlow", new Color(0.3f, 0.7f, 0.2f), false, true);
            FuelDebuff = NewBuff("SkillPackFuel", new Color(0.6f, 0.2f, 0.9f), true, true);
            RecalculateStatsAPI.GetStatCoefficients += (body, args) =>
            {
                if (!body) return;
                if (body.HasBuff(ThornSlow)) args.moveSpeedReductionMultAdd += 0.11f;
                int f = body.GetBuffCount(FuelDebuff);
                if (f > 0)
                {
                    args.moveSpeedReductionMultAdd += 0.05f * f;
                    args.attackSpeedReductionMultAdd += 0.05f * f;
                    args.damageMultAdd -= 0.05f * f;
                    args.jumpPowerMultAdd -= 0.05f * f;
                }
            };
        }

        public static BuffDef NewBuff(string name, Color color, bool debuff, bool stack)
        {
            var b = ScriptableObject.CreateInstance<BuffDef>();
            b.name = name; b.buffColor = color; b.canStack = stack; b.isDebuff = debuff;
            try
            {
                var tex = Plugin.Load<Texture2D>("RoR2/Base/Common/texBuffGenericShield.tif");
                if (tex) b.iconSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            catch { }
            ContentAddition.AddBuffDef(b);
            return b;
        }

        public static void Try(string what, Action a)
        {
            try { a(); } catch (Exception e) { Plugin.Log.LogError("Failed to register " + what + ": " + e); }
        }

        // Create a skill and add it as a variant to one of the body's slots. Icon: an existing skill's icon.
        public static SkillDef Reg(string bodyKey, string slot, string name, string title, string desc, Type state, float cd,
                                   string iconKey, string machine = "Weapon", bool combat = true, bool keyPress = true, int stock = 1)
        {
            var body = Plugin.Load<GameObject>(bodyKey);
            if (!body) { Plugin.Log.LogError(title + ": body " + bodyKey + " not found."); return null; }
            var loc = body.GetComponent<SkillLocator>();
            if (!loc) { Plugin.Log.LogError(title + ": no SkillLocator."); return null; }
            var def = Plugin.MakeSkill(name, state, machine, cd, title, desc, stock);
            def.isCombatSkill = combat; def.mustKeyPress = keyPress;
            if (!string.IsNullOrEmpty(iconKey)) def.icon = Plugin.IconOf(iconKey);
            GenericSkill gs = slot == "primary" ? loc.primary : slot == "secondary" ? loc.secondary : slot == "utility" ? loc.utility : loc.special;
            if (!gs) { Plugin.Log.LogError(title + ": slot " + slot + " missing."); return null; }
            Plugin.AddVariant(body, gs, def);
            Defs[name] = def;
            return def;
        }

        public static void Fx(string key, Vector3 pos, float scale = 1f, Quaternion? rot = null)
        {
            var p = Plugin.Load<GameObject>(key);
            if (p) FxPrefab(p, pos, scale, rot);
        }

        public static void FxPrefab(GameObject p, Vector3 pos, float scale = 1f, Quaternion? rot = null)
        {
            try { EffectManager.SpawnEffect(p, new EffectData { origin = pos, scale = scale, rotation = rot ?? Quaternion.identity }, NetworkServer.active); }
            catch (Exception e) { Plugin.Log.LogWarning("Fx failed: " + e.Message); }
        }

        public static List<HealthComponent> Enemies(GameObject owner, Vector3 pos, float r)
        {
            var list = new List<HealthComponent>();
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) return list;
            var team = body.teamComponent.teamIndex;
            var seen = new HashSet<HealthComponent>();
            foreach (var c in Physics.OverlapSphere(pos, r, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
            {
                var hb = c.GetComponent<HurtBox>();
                var hc = hb ? hb.healthComponent : null;
                if (!hc || !hc.alive || !seen.Add(hc)) continue;
                if (hc.body.teamComponent.teamIndex == team) continue;
                list.Add(hc);
            }
            return list;
        }

        public static void Hit(HealthComponent hc, GameObject owner, float damage, Vector3 force, DamageType type = DamageType.Generic, float proc = 1f)
        {
            if (!hc || !hc.alive) return;
            var ob = owner ? owner.GetComponent<CharacterBody>() : null;
            hc.TakeDamage(new DamageInfo
            {
                attacker = owner, inflictor = owner, damage = damage, crit = ob && ob.RollCrit(),
                position = hc.body.corePosition, force = force, procCoefficient = proc,
                damageType = type, damageColorIndex = DamageColorIndex.Default
            });
        }

        public static void Blast(GameObject owner, Vector3 pos, float radius, float coef, float force = 0f, DamageType type = DamageType.Generic)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) return;
            new BlastAttack
            {
                attacker = owner, inflictor = owner, teamIndex = body.teamComponent.teamIndex, position = pos, radius = radius,
                baseDamage = body.damage * coef, baseForce = force, crit = body.RollCrit(), damageType = type,
                falloffModel = BlastAttack.FalloffModel.None, procCoefficient = 1f, attackerFiltering = AttackerFiltering.NeverHitSelf,
                damageColorIndex = DamageColorIndex.Default
            }.Fire();
        }

        // Rough "is a boss" test used by knockback and freeze rules.
        public static bool IsBoss(CharacterBody b) => b && b.isBoss;
    }

    // Skill states derive from this for small animation / muzzle helpers.
    public abstract class KState : BaseSkillState
    {
        protected bool TryPlay(string[] layers, string[] states, float dur)
        {
            var a = GetModelAnimator();
            if (!a) return false;
            foreach (var l in layers)
            {
                int li = a.GetLayerIndex(l);
                if (li < 0) continue;
                foreach (var st in states)
                {
                    if (!a.HasState(li, Animator.StringToHash(st))) continue;
                    string rate = st + ".playbackRate"; bool has = false;
                    foreach (var p in a.parameters) if (p.name == rate) has = true;
                    if (has) PlayAnimation(l, st, rate, dur); else PlayAnimation(l, st);
                    return true;
                }
            }
            return false;
        }

        // Plays the animation a stock state is configured with (by its EntityStateConfiguration asset), falling back to a name.
        protected bool PlayEsc(string escKey, string fallback, float dur)
        {
            var a = GetModelAnimator();
            if (!a) return false;
            string state = Plugin.EscString(escKey, "animationStateName") ?? fallback;
            string rate = Plugin.EscString(escKey, "animationPlaybackRateParam") ?? (state + ".playbackRate");
            string cfgLayer = Plugin.EscString(escKey, "animationLayerName");
            var layers = new List<string>();
            if (!string.IsNullOrEmpty(cfgLayer)) layers.Add(cfgLayer);
            layers.Add("Gesture, Override"); layers.Add("Gesture, Additive");
            foreach (var layer in layers)
            {
                int li = a.GetLayerIndex(layer);
                if (li < 0 || !a.HasState(li, Animator.StringToHash(state))) continue;
                bool hasRate = false;
                foreach (var p in a.parameters) if (p.name == rate) hasRate = true;
                if (hasRate) PlayAnimation(layer, state, rate, dur); else PlayAnimation(layer, state);
                return true;
            }
            return false;
        }

        protected Transform Muz(params string[] names)
        {
            foreach (var n in names) { var t = FindModelChild(n); if (t) return t; }
            return null;
        }

        protected void Op(string id, Vector3 a, Vector3 b, float f1 = 0f, float f2 = 0f, GameObject target = null)
            => SkillOps.Send(gameObject, id, a, b, f1, f2, target);
    }

    // Server-side operations requested by skill states (so damage and forces always run on the server).
    public static class SkillOps
    {
        public delegate void Handler(GameObject owner, Vector3 a, Vector3 b, float f1, float f2, GameObject target);
        public static readonly Dictionary<string, Handler> Handlers = new Dictionary<string, Handler>();

        public static void Send(GameObject owner, string op, Vector3 a, Vector3 b, float f1, float f2, GameObject target)
        {
            if (!owner) return;
            if (NetworkServer.active) Run(owner, op, a, b, f1, f2, target);
            else new SkillOpMsg(owner, op, a, b, f1, f2, target).Send(NetworkDestination.Server);
        }

        public static void Run(GameObject owner, string op, Vector3 a, Vector3 b, float f1, float f2, GameObject target)
        {
            if (!Handlers.TryGetValue(op, out var h)) { Plugin.Log.LogWarning("Unknown skill op " + op); return; }
            try { h(owner, a, b, f1, f2, target); }
            catch (Exception e) { Plugin.Log.LogError("Skill op " + op + " failed: " + e); }
        }

        public static void Add(string op, Handler h) { Handlers[op] = h; }
    }

    public class SkillOpMsg : INetMessage
    {
        NetworkInstanceId id, tid; string op; Vector3 a, b; float f1, f2;
        public SkillOpMsg() { }
        public SkillOpMsg(GameObject owner, string op, Vector3 a, Vector3 b, float f1, float f2, GameObject target)
        {
            id = owner.GetComponent<NetworkIdentity>().netId;
            var ni = target ? target.GetComponent<NetworkIdentity>() : null;
            tid = ni ? ni.netId : NetworkInstanceId.Invalid;
            this.op = op; this.a = a; this.b = b; this.f1 = f1; this.f2 = f2;
        }
        public void Serialize(NetworkWriter w) { w.Write(id); w.Write(tid); w.Write(op); w.Write(a); w.Write(b); w.Write(f1); w.Write(f2); }
        public void Deserialize(NetworkReader r) { id = r.ReadNetworkId(); tid = r.ReadNetworkId(); op = r.ReadString(); a = r.ReadVector3(); b = r.ReadVector3(); f1 = r.ReadSingle(); f2 = r.ReadSingle(); }
        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var o = Util.FindNetworkObject(id);
            var t = tid.IsEmpty() ? null : Util.FindNetworkObject(tid);
            if (o) SkillOps.Run(o, op, a, b, f1, f2, t);
        }
    }
}
