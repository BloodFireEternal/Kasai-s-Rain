using EntityStates;
using R2API;
using R2API.Networking.Interfaces;
using RoR2;
using RoR2.Skills;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Void Fiend primary alt. A single-fire, short-range, piercing beam in a lighter purple than Corrupted Drown,
    // with distance-based knockback. Hold to charge: bigger, stronger, longer. Corrupted: twice the damage and
    // twice the size (swelling while it charges and shrinking back to size as it fires).
    public static class EvaporateSkill
    {
        public static SkillDef Def;

        public const float ChargeTime = 1.2f;
        public const float BaseLength = 18f, MaxLength = 30f;
        public const float BaseRadius = 1.0f, MaxRadius = 2.0f;
        public const float BaseDamage = 3f, MaxDamage = 9f;           // multiples of damage stat (placeholders)
        public const float ForceNear = 1200f, ForceFar = 300f;        // slight knockback, stronger up close
        public const float CorruptedMult = 2f;                        // corrupted: twice as thick
        public const float CorruptedLength = 0.5f, CorruptedDamage = 1.5f;   // half as long, half again as strong
        public const float Recovery = 0.45f;

        public static GameObject TracerFx;
        public static void Register()
        {
            var body = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBody.prefab");
            if (!body) { Plugin.Log.LogError("VoidSurvivorBody not found, Evaporate not added."); return; }

            Def = Plugin.MakeSkill("VoidEvaporate", typeof(EvaporateState), "Weapon", 0f, "Evaporate",
                "Fire a short-range <style=cIsDamage>piercing</style> void beam for <style=cIsDamage>300% damage</style> with slight knockback, stronger up close. " +
                "<style=cIsUtility>Hold to charge</style> for a bigger, longer, harder-hitting beam (up to 900%). " +
                "While <style=cIsVoid>Corrupted</style>, the beam is <style=cIsDamage>twice as thick, half as long and 50% stronger</style>.");
            Def.mustKeyPress = false;
            Def.isCombatSkill = true;
            Def.icon = EmbeddedIcon("Evaporate.png") ?? Plugin.IconOf("RoR2/DLC1/VoidSurvivor/FireHandBeam.asset");
            try
            {
                var trc = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamCorrupt.prefab");
                if (trc)
                {
                    TracerFx = PrefabAPI.InstantiateClone(trc, "EvaporateBeamTracer", false);
                    XiColor.RecolorObject(TracerFx, Light);
                    ForcePurple(TracerFx);
                    foreach (var lr in TracerFx.GetComponentsInChildren<LineRenderer>(true))
                    {
                        var gr = new Gradient();
                        gr.SetKeys(new[] { new GradientColorKey(Light(Color.white), 0f), new GradientColorKey(Light(Color.white), 1f) },
                                   new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                        lr.colorGradient = gr;
                    }
                    if (TracerFx.GetComponent<EffectComponent>()) ContentAddition.AddEffect(TracerFx);
                    else { Plugin.Log.LogWarning("Evaporate tracer clone has no EffectComponent, using the stock corrupt beam."); TracerFx = null; }
                }
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("Evaporate tracer clone: " + ex.Message); }
            var loc = body.GetComponent<SkillLocator>();
            Plugin.AddVariant(body, loc.primary, Def);

            R2API.Networking.NetworkingAPI.RegisterMessageType<EvaporateMessage>();

            // Corrupting normally swaps the primary for Corrupted Drown; keep Evaporate there instead (it handles corruption itself).
            try
            {
                var t = typeof(EntityStates.VoidSurvivor.CorruptMode.CorruptMode);
                var harmony = new HarmonyLib.Harmony("com.bloodfireeternal.skillpack.evaporate");
                harmony.Patch(t.GetMethod("OnEnter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(EvaporateSkill).GetMethod(nameof(KeepSkillPrefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            }
            catch (System.Exception e) { Plugin.Log.LogError("Evaporate corrupt-mode patch failed: " + e); }
        }

        // The icon the user supplied, embedded in the DLL.
        public static Sprite EmbeddedIcon(string name)
        {
            try
            {
                using (var s = typeof(EvaporateSkill).Assembly.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    var bytes = new byte[s.Length]; s.Read(bytes, 0, bytes.Length);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(tex, bytes)) return null;
                    return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                }
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("Embedded icon failed: " + ex.Message); return null; }
        }

        static void KeepSkillPrefix(EntityStates.VoidSurvivor.CorruptMode.CorruptMode __instance)
        {
            try
            {
                var sl = ((EntityStates.EntityState)__instance).outer.GetComponent<SkillLocator>();
                if (!sl || !sl.primary || sl.primary.baseSkill != Def) return;
                const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var f = typeof(EntityStates.VoidSurvivor.CorruptMode.CorruptMode).GetField("primaryOverrideSkillDef", F);
                if (f != null) f.SetValue(__instance, Def);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Evaporate keep skill: " + e.Message); }
        }

        public static float Charge01(float t) => Mathf.Clamp01(t / ChargeTime);

        // Server: damage and push everything along the beam. Walls stop it; enemies do not.
        public static void Apply(GameObject owner, Vector3 origin, Vector3 dir, float charge, bool corrupted)
        {
            if (!NetworkServer.active || !owner) return;
            var body = owner.GetComponent<CharacterBody>();
            if (!body) return;
            float mult = corrupted ? CorruptedMult : 1f;
            float length = Mathf.Lerp(BaseLength, MaxLength, charge) * (corrupted ? CorruptedLength : 1f);
            float radius = Mathf.Lerp(BaseRadius, MaxRadius, charge) * mult;
            float damage = Mathf.Lerp(BaseDamage, MaxDamage, charge) * (corrupted ? CorruptedDamage : 1f);
            if (Physics.Raycast(origin, dir, out var wall, length, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) length = wall.distance;

            var seen = new HashSet<HealthComponent>();
            foreach (var h in Physics.SphereCastAll(origin, radius, dir, length, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
            {
                var hb = h.collider.GetComponent<HurtBox>();
                var hc = hb ? hb.healthComponent : null;
                if (!hc || !hc.alive || !seen.Add(hc)) continue;
                if (hc.body == body || hc.body.teamComponent.teamIndex == body.teamComponent.teamIndex) continue;
                float dist = Vector3.Distance(origin, hc.body.corePosition);
                float f = Mathf.Lerp(ForceNear, ForceFar, Mathf.Clamp01(dist / length)) * (1f + charge);
                hc.TakeDamage(new DamageInfo
                {
                    attacker = owner,
                    inflictor = owner,
                    damage = body.damage * damage,
                    crit = body.RollCrit(),
                    position = hc.body.corePosition,
                    force = dir * f,
                    procCoefficient = 1f,
                    damageType = DamageType.Generic,
                    damageColorIndex = DamageColorIndex.Void
                });

            }
        }

        // Particle start colours, trails and lights ignore material recolouring, so set them to the purple directly.
        public static void ForcePurple(GameObject go)
        {
            var c = Light(Color.white); c.a = 1f;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = ps.main; m.startColor = c;
                var col = ps.colorOverLifetime; col.enabled = false;
            }
            foreach (var tr in go.GetComponentsInChildren<TrailRenderer>(true)) { tr.startColor = c; tr.endColor = new Color(c.r, c.g, c.b, 0f); }
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.color = c;
            foreach (var lr in go.GetComponentsInChildren<LineRenderer>(true)) { lr.startColor = c; lr.endColor = c; }
        }

        // Light purple, brighter than the Corrupted Drown's deep purple.
        public static Color Light(Color c)
        {
            Color.RGBToHSV(c, out _, out _, out _);
            var o = Color.HSVToRGB(0.76f, 0.38f, 1f);
            o.a = c.a;
            return o;
        }
    }

    public class EvaporateMessage : INetMessage
    {
        NetworkInstanceId netId; Vector3 origin, dir; float charge; bool corrupted;
        public EvaporateMessage() { }
        public EvaporateMessage(GameObject owner, Vector3 origin, Vector3 dir, float charge, bool corrupted)
        { netId = owner.GetComponent<NetworkIdentity>().netId; this.origin = origin; this.dir = dir; this.charge = charge; this.corrupted = corrupted; }
        public void Serialize(NetworkWriter w) { w.Write(netId); w.Write(origin); w.Write(dir); w.Write(charge); w.Write(corrupted); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); origin = r.ReadVector3(); dir = r.ReadVector3(); charge = r.ReadSingle(); corrupted = r.ReadBoolean(); }
        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            if (obj) EvaporateSkill.Apply(obj, origin, dir, charge, corrupted);
        }
    }

    public class EvaporateState : BaseSkillState
    {
        float charge;
        bool fired, corrupted;
        VoidSurvivorController vsc;
        GameObject chargeFx, beamObject;
        float fireTime, startWidth, endWidth;
        Vector3 beamStart, beamEnd;

        bool Play(string cfgKey, string fallbackState, float duration)
        {
            var a = GetModelAnimator();
            if (!a) return false;
            string state = Plugin.EscString(cfgKey, "animationStateName") ?? fallbackState;
            string rate = Plugin.EscString(cfgKey, "animationPlaybackRateParam") ?? (state + ".playbackRate");
            string cfgLayer = Plugin.EscString(cfgKey, "animationLayerName");
            var layers = new List<string>();
            if (!string.IsNullOrEmpty(cfgLayer)) layers.Add(cfgLayer);
            layers.Add("Gesture, Override"); layers.Add("Gesture, Additive");
            foreach (var layer in layers)
            {
                int li = a.GetLayerIndex(layer);
                if (li < 0 || !a.HasState(li, Animator.StringToHash(state))) continue;
                bool hasRate = false;
                foreach (var p in a.parameters) if (p.name == rate) hasRate = true;
                if (hasRate) PlayAnimation(layer, state, rate, duration); else PlayAnimation(layer, state);
                return true;
            }
            return false;
        }

        Transform Muzzle()
        {
            foreach (var n in new[] { Plugin.EscString("RoR2/DLC1/VoidSurvivor/EntityStates.VoidSurvivor.Weapon.FireHandBeam.asset", "muzzle"), "MuzzleHandBeam", "MuzzleRight", "Muzzle" })
            { if (string.IsNullOrEmpty(n)) continue; var t = FindModelChild(n); if (t) return t; }
            return null;
        }

        public override void OnEnter()
        {
            base.OnEnter();
            vsc = GetComponent<VoidSurvivorController>();
            if (!Play("RoR2/DLC1/VoidSurvivor/EntityStates.VoidSurvivor.Weapon.ChargeHandBeam.asset", "ChargeHandBeam", EvaporateSkill.ChargeTime)) Plugin.Log.LogWarning("Evaporate: no charge animation found");
            // The game's own black-hole charge effect at the hand (corrupted variant when corrupted), not recoloured.
            try
            {
                bool corr = vsc && vsc.isCorrupted;
                var cfx = Plugin.Load<GameObject>(corr ? "RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamChargeCorrupt.prefab" : "RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamCharge.prefab");
                var m = Muzzle();
                if (cfx && isAuthority)
                {
                    chargeFx = Object.Instantiate(cfx, m ? m : gameObject.transform);
                    chargeFx.transform.localPosition = Vector3.zero;
                    chargeFx.transform.localRotation = Quaternion.identity;
                    foreach (var d in chargeFx.GetComponentsInChildren<DestroyOnTimer>(true)) Object.Destroy(d);
                    foreach (var ec in chargeFx.GetComponentsInChildren<EffectComponent>(true)) Object.Destroy(ec);
                    foreach (var ps in chargeFx.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        var mn = ps.main; mn.loop = true; mn.playOnAwake = true; ps.Play(true);
                        Plugin.Log.LogInfo("Evaporate charge ps " + ps.name + " world=" + (mn.simulationSpace == ParticleSystemSimulationSpace.World));
                    }
                    foreach (var r in chargeFx.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
                    chargeFx.SetActive(true);
                    Plugin.Log.LogInfo("Evaporate charge effect on " + (m ? m.name : "body (no muzzle found)"));
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Evaporate charge effect: " + e.Message); }
        }

        void Fire()
        {
            fired = true;
            fireTime = fixedAge;
            corrupted = vsc && vsc.isCorrupted;
            var ray = GetAimRay();
            var m = Muzzle();
            beamStart = m ? m.position : ray.origin;
            float mult = corrupted ? EvaporateSkill.CorruptedMult : 1f;
            float length = Mathf.Lerp(EvaporateSkill.BaseLength, EvaporateSkill.MaxLength, charge) * (corrupted ? EvaporateSkill.CorruptedLength : 1f);
            if (Physics.Raycast(ray.origin, ray.direction, out var wall, length, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) length = wall.distance;
            beamEnd = ray.origin + ray.direction * length;
            endWidth = Mathf.Lerp(0.5f, 1.1f, charge);
            startWidth = endWidth * mult * 1.0f;   // corrupted: starts twice as big, then shrinks back on firing
            if (corrupted) startWidth = endWidth * 2f;

            // Impact bursts on everything the beam passes through, in the same light purple as the beam (local to the caster).
            try
            {
                var imp = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamImpact.prefab");
                float rad = Mathf.Lerp(EvaporateSkill.BaseRadius, EvaporateSkill.MaxRadius, charge) * mult;
                var seenH = new HashSet<HealthComponent>();
                foreach (var h in Physics.SphereCastAll(ray.origin, rad, ray.direction, length, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
                {
                    var hb = h.collider.GetComponent<HurtBox>();
                    var hc = hb ? hb.healthComponent : null;
                    if (!imp || !hc || !hc.alive || !seenH.Add(hc) || hc.body == characterBody || hc.body.teamComponent.teamIndex == characterBody.teamComponent.teamIndex) continue;
                    var go = Object.Instantiate(imp, hc.body.corePosition, Quaternion.identity);
                    go.transform.localScale = Vector3.one * rad;
                    XiColor.RecolorObject(go, EvaporateSkill.Light); EvaporateSkill.ForcePurple(go);
                    Object.Destroy(go, 2f);
                }
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("Evaporate impact: " + ex.Message); }

            if (NetworkServer.active) EvaporateSkill.Apply(gameObject, ray.origin, ray.direction, charge, corrupted);
            else new EvaporateMessage(gameObject, ray.origin, ray.direction, charge, corrupted).Send(R2API.Networking.NetworkDestination.Server);

            if (chargeFx) Object.Destroy(chargeFx);
            if (!Play("RoR2/DLC1/VoidSurvivor/EntityStates.VoidSurvivor.Weapon.FireHandBeam.asset", "FireHandBeam", EvaporateSkill.Recovery)) Plugin.Log.LogWarning("Evaporate: no fire animation found");
            var mf = Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamMuzzleflash.prefab");
            if (mf) EffectManager.SimpleMuzzleFlash(mf, gameObject, "MuzzleHandBeam", false);

            try
            {
                var tr = EvaporateSkill.TracerFx ?? Plugin.Load<GameObject>("RoR2/DLC1/VoidSurvivor/VoidSurvivorBeamCorrupt.prefab");
                if (tr)
                {
                    Vector3 s0 = beamStart;
                    var cl = GetModelChildLocator(); var mz = cl ? cl.FindChild("MuzzleHandBeam") : null;
                    if (mz) s0 = mz.position;
                    EffectManager.SpawnEffect(tr, new EffectData { origin = beamEnd, start = s0, scale = Mathf.Lerp(1f, 2.5f, charge) * mult }, false);
                    Plugin.Log.LogInfo("Evaporate tracer spawned " + s0 + " -> " + beamEnd);
                }
                // The beam itself, drawn with the same material the Xi beam uses (known to render): a wide purple body and a bright core.
                Vector3 b0 = beamStart;
                var cl2 = GetModelChildLocator(); var mz2 = cl2 ? cl2.FindChild("MuzzleHandBeam") : null;
                if (mz2) b0 = mz2.position;
                float w2 = Mathf.Lerp(EvaporateSkill.BaseRadius, EvaporateSkill.MaxRadius, charge) * mult;
                EvaporateBeam.Spawn(b0, beamEnd, w2 * 1.3f, EvaporateSkill.Light(Color.white), EvaporateSkill.Recovery);
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("Evaporate beam: " + ex.Message); }
        }

        static void Destroy2(Component c) { Object.Destroy(c); }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!fired)
            {
                charge = EvaporateSkill.Charge01(fixedAge);
                // Grow the charge effect while holding; twice as big when corrupted.
                if (chargeFx) chargeFx.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.6f, charge) * ((vsc && vsc.isCorrupted) ? 2f : 1f);
                if (isAuthority && (!inputBank.skill1.down && fixedAge >= 0.1f)) Fire();
                return;
            }
            float t = fixedAge - fireTime;
            if (beamObject)
            {
                float k = Mathf.Clamp01(t / 0.3f);
                float fade = Mathf.Clamp01(1f - (t - 0.15f) / (EvaporateSkill.Recovery - 0.15f));
                float wdt = Mathf.Lerp(startWidth, endWidth, k) * fade;
                foreach (var lr in beamObject.GetComponentsInChildren<LineRenderer>(true)) { lr.widthMultiplier = wdt; lr.SetPosition(0, beamStart); }
            }
            if (isAuthority && t >= EvaporateSkill.Recovery) outer.SetNextStateToMain();
        }

        public override void OnExit()
        {
            if (chargeFx) Object.Destroy(chargeFx);
            if (beamObject) Object.Destroy(beamObject);
            if (!fired) PlayCrossfade("Gesture, Override", "BufferEmpty", 0.1f);
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => fired ? InterruptPriority.Skill : InterruptPriority.PrioritySkill;
    }
}


namespace SkillPack
{
    // A fading, shrinking beam between two points, drawn with the Xi construct beam material.
    public class EvaporateBeam : MonoBehaviour
    {
        LineRenderer body, core; float life, age, w;
        public static void Spawn(Vector3 a, Vector3 b, float width, Color color, float life)
        {
            var go = new GameObject("EvaporateBeam");
            var e = go.AddComponent<EvaporateBeam>();
            e.life = Mathf.Max(0.3f, life); e.w = width;
            var src = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
            LineRenderer Mk(string n, Color c)
            {
                var g = new GameObject(n); g.transform.SetParent(go.transform, false);
                var l = g.AddComponent<LineRenderer>();
                l.positionCount = 2; l.useWorldSpace = true; l.numCapVertices = 6; l.textureMode = LineTextureMode.Stretch;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.SetPosition(0, a); l.SetPosition(1, b);
                if (src) { var m = new Material(src); foreach (var p in new[] { "_TintColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, c); l.sharedMaterial = m; }
                l.startColor = l.endColor = c;
                return l;
            }
            e.body = Mk("body", new Color(color.r, color.g, color.b, 0.8f));
            e.core = Mk("core", new Color(1f, 0.95f, 1f, 1f));
        }
        void Update()
        {
            age += Time.deltaTime;
            float k = age / life;
            if (k >= 1f) { Destroy(gameObject); return; }
            float fade = 1f - k * k;
            body.widthMultiplier = w * fade; core.widthMultiplier = w * 0.35f * fade;
        }
    }
}
