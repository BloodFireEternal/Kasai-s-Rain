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
    // Artificer secondary alt. Hold to preview a zone and charge; release to Geo-Lock enemies inside it: they
    // cannot move, turn or use movement abilities until the debuff ends. Small enemies need no charge, large
    // ones need half a charge, bosses need a full charge and are only held for 2s. Numbers are as specified.
    public static class GeoLockSkill
    {
        public static SkillDef Def;
        public static BuffDef Buff;

        public const float Radius = 8f, ZoneBonus = 0.5f;          // charged zone is 50% bigger
        public const float ChargeTime = 3f, Range = 40f, Cooldown = 8f;
        public const float LockMin = 3f, LockMax = 5f, BossLock = 2f;
        public const float LargeNeeds = 0.5f, BossNeeds = 1f;       // charge fraction required
        public const float Damage = 0.3f;                           // 3/10 damage

        public static void Register()
        {
            var mage = Plugin.LoadBody("Prefabs/CharacterBodies/MageBody");
            if (!mage) { Plugin.Log.LogError("MageBody not found, Geo-Lock not added."); return; }

            Buff = ScriptableObject.CreateInstance<BuffDef>();
            Buff.name = "SkillPackGeoLock";
            Buff.buffColor = new Color(0.55f, 0.6f, 0.7f);
            Buff.canStack = false;
            Buff.isDebuff = true;
            try
            {
                var tex = Plugin.Load<Texture2D>("RoR2/Base/Nullifier/texBuffNullifiedIcon.tif");
                if (tex) Buff.iconSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            catch { }
            ContentAddition.AddBuffDef(Buff);
            BuffVisuals.Init();

            Def = Plugin.MakeSkill("MageGeoLock", typeof(GeoLockState), "Weapon", Cooldown, "Geo-Lock",
                "Hold to preview a zone, release to <style=cIsUtility>Geo-Lock</style> enemies inside it for 3s: they cannot move, turn or use movement skills, and take <style=cIsDamage>30% damage</style>. " +
                "Only small enemies are held by a tap. <style=cIsUtility>Charge for 3s</style> to hold large enemies (half charge), bosses (full charge, 2s only), " +
                "enlarge the zone up to <style=cIsUtility>50%</style> and extend the lock up to <style=cIsUtility>5s</style>.");
            Def.mustKeyPress = true;
            Def.isCombatSkill = true;
            Def.icon = XiColor.RecolorSprite(Plugin.IconOf("RoR2/Base/Mage/MageBodyNovaBomb.asset"));   // her Charged Nova orb, in Xi yellow
            Plugin.AddVariant(mage, mage.GetComponent<SkillLocator>().secondary, Def);

            R2API.Networking.NetworkingAPI.RegisterMessageType<GeoLockMessage>();
        }

        public static float ZoneRadius(float charge) => Radius * (1f + ZoneBonus * charge);

        // Server: lock every eligible enemy inside the zone.
        public static void Apply(GameObject owner, Vector3 point, float charge)
        {
            if (!NetworkServer.active || !owner || Buff == null) return;
            var ownerBody = owner.GetComponent<CharacterBody>();
            if (!ownerBody) return;
            charge = Mathf.Clamp01(charge);
            float radius = ZoneRadius(charge);
            var seen = new HashSet<CharacterBody>();
            int locked = 0;
            foreach (var c in Physics.OverlapSphere(point, radius, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
            {
                var hb = c.GetComponent<HurtBox>();
                var hc = hb ? hb.healthComponent : null;
                var body = hc ? hc.body : null;
                if (!body || !hc.alive || !seen.Add(body)) continue;
                if (body.teamComponent.teamIndex == ownerBody.teamComponent.teamIndex) continue;

                bool boss = body.isBoss || body.isChampion;
                bool large = !boss && body.hullClassification >= HullClassification.Golem;
                if (boss && charge < BossNeeds - 0.02f) continue;
                if (large && charge < LargeNeeds) continue;

                float dur = boss ? BossLock : Mathf.Lerp(LockMin, LockMax, charge);
                body.AddTimedBuff(Buff, dur);
                var held = body.GetComponent<GeoLockedBody>() ?? body.gameObject.AddComponent<GeoLockedBody>();
                held.Lock();
                hc.TakeDamage(new DamageInfo
                {
                    attacker = owner,
                    damage = ownerBody.damage * Damage,
                    position = body.corePosition,
                    crit = false,
                    procCoefficient = 0.5f,
                    damageType = DamageType.Generic,
                    damageColorIndex = DamageColorIndex.Default
                });
                locked++;
            }
            // Slam like a Beetle Guard's ground slam.
            var slam = Plugin.StaticOf<GameObject>("EntityStates.BeetleGuardMonster.GroundSlam", "slamEffectPrefab")
                       ?? Plugin.Load<GameObject>("RoR2/Base/BeetleGuard/BeetleGuardGroundSlam.prefab");
            if (slam) EffectManager.SpawnEffect(slam, new EffectData { origin = point, scale = radius / 5f }, true);
            Plugin.Log.LogInfo("Geo-Lock cast: charge=" + charge.ToString("0.00") + " radius=" + radius.ToString("0.0") + " locked=" + locked);
        }
    }

    // Holds a body in place while it has the Geo-Lock debuff (server side).
    public class GeoLockedBody : MonoBehaviour
    {
        CharacterBody body; CharacterMotor motor; CharacterDirection dir; Rigidbody rb;
        Vector3 pos; bool locked;

        void Awake() { body = GetComponent<CharacterBody>(); motor = GetComponent<CharacterMotor>(); dir = GetComponent<CharacterDirection>(); rb = GetComponent<Rigidbody>(); }

        public void Lock() { pos = transform.position; locked = true; }

        void FixedUpdate()
        {
            if (!locked) return;
            if (!body || !body.HasBuff(GeoLockSkill.Buff)) { locked = false; return; }
            if (body.inputBank) body.inputBank.moveVector = Vector3.zero;
            if (dir) dir.moveVector = Vector3.zero;
            if (motor)
            {
                motor.velocity = Vector3.zero;
                motor.rootMotion = Vector3.zero;
                if (motor.Motor) motor.Motor.SetPosition(pos);
            }
            else if (rb && !rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.position = pos; }
        }
    }

    public class GeoLockMessage : INetMessage
    {
        NetworkInstanceId netId; Vector3 point; float charge;
        public GeoLockMessage() { }
        public GeoLockMessage(GameObject owner, Vector3 point, float charge)
        { netId = owner.GetComponent<NetworkIdentity>().netId; this.point = point; this.charge = charge; }
        public void Serialize(NetworkWriter w) { w.Write(netId); w.Write(point); w.Write(charge); }
        public void Deserialize(NetworkReader r) { netId = r.ReadNetworkId(); point = r.ReadVector3(); charge = r.ReadSingle(); }
        public void OnReceived()
        {
            if (!NetworkServer.active) return;
            var obj = Util.FindNetworkObject(netId);
            if (obj) GeoLockSkill.Apply(obj, point, charge);
        }
    }

    // Hold: a ground zone preview follows the aim point and grows with charge. Release: cast.
    public class GeoLockState : BaseSkillState
    {
        GameObject indicator;
        LineRenderer ring;
        const int RingPoints = 72;
        float charge;
        Vector3 point;

        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority)
            {
                // A white circle drawn onto the terrain, like the Ice Wall preview.
                indicator = new GameObject("GeoLockRing");
                ring = indicator.AddComponent<LineRenderer>();
                ring.loop = true; ring.useWorldSpace = true; ring.positionCount = RingPoints;
                ring.widthMultiplier = 0.25f; ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var src = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
                if (src)
                {
                    var m = new Material(src);
                    foreach (var p in new[] { "_TintColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, Color.white);
                    ring.sharedMaterial = m;
                }
                ring.startColor = ring.endColor = Color.white;
            }
            UpdatePreview();
            Play("PrepWall", "PrepWall.playbackRate", 0.6f);   // the Ice Wall's pose
        }

        bool Play(string state, string rate, float duration)
        {
            var a = GetModelAnimator();
            if (!a) return false;
            foreach (var layer in new[] { "Gesture, Additive", "Gesture, Override" })
            {
                int li = a.GetLayerIndex(layer);
                if (li < 0 || !a.HasState(li, Animator.StringToHash(state))) continue;
                bool hasRate = false;
                foreach (var pr in a.parameters) if (pr.name == rate) hasRate = true;
                if (hasRate) PlayAnimation(layer, state, rate, duration); else PlayAnimation(layer, state);
                return true;
            }
            return false;
        }

        void UpdatePreview()
        {
            charge = Mathf.Clamp01(fixedAge / GeoLockSkill.ChargeTime);
            var ray = GetAimRay();
            int mask = LayerIndex.world.mask;
            point = ray.origin + ray.direction * GeoLockSkill.Range;
            if (Physics.Raycast(ray, out var hit, GeoLockSkill.Range, mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            else if (Physics.Raycast(point + Vector3.up * 5f, Vector3.down, out hit, 60f, mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            if (ring)
            {
                float r = GeoLockSkill.ZoneRadius(charge);
                for (int i = 0; i < RingPoints; i++)
                {
                    float a = i * Mathf.PI * 2f / RingPoints;
                    var p = point + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (Physics.Raycast(p + Vector3.up * 8f, Vector3.down, out var h, 24f, mask, QueryTriggerInteraction.Ignore)) p = h.point;
                    ring.SetPosition(i, p + Vector3.up * 0.15f);
                }
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            UpdatePreview();
            if (!inputBank.skill2.down)
            {
                if (NetworkServer.active) GeoLockSkill.Apply(gameObject, point, charge);
                else new GeoLockMessage(gameObject, point, charge).Send(R2API.Networking.NetworkDestination.Server);
                Play("FireWall", "FireWall.playbackRate", 0.4f);   // the Ice Wall's cast
                outer.SetNextStateToMain();
            }
        }

        public override void OnExit()
        {
            if (indicator) Object.Destroy(indicator);
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}
