using EntityStates;
using R2API;
using RoR2;
using RoR2.CharacterAI;
using System.Collections.Generic;
using UnityEngine;

namespace SkillPack
{
    // Engineer utility "Healing Turret": a mobile (walking) turret that follows its owner with the stock mobile-turret AI,
    // keeps its head pointed straight up, and latches healing tethers onto nearby allies.
    public static class HealingTurretKit
    {
        public static GameObject Body, Master;
        public const float Range = 22f, HealPerSec = 0.07f, OwnerBonus = 1.5f;   // fraction of max health per second
        public const int MaxTethers = 3;
        static readonly Dictionary<GameObject, CharacterMaster> byOwner = new Dictionary<GameObject, CharacterMaster>();

        public static void Register()
        {
            var def = Kit.Reg("RoR2/Base/Engi/EngiBody.prefab", "utility", "EngiHealTurret", "Healing Turret",
                "Place a <style=cIsHealing>mobile healing turret</style> that follows you with its head locked upward. " +
                "It latches <style=cIsHealing>healing tethers</style> onto up to 3 nearby allies, restoring <style=cIsHealing>7% max health per second</style>. " +
                "Only 1 can exist at a time.",
                typeof(HealTurretState), 20f, "RoR2/Base/Engi/EngiBodyPlaceWalkerTurret.asset", "Weapon", false, true);
            Kit.Try("HealTurret icon", () =>
            {
                if (def && def.icon) def.icon = IconKit.Map(def.icon, c => IconKit.Hue(c, 0.36f, 1.1f));
            });
            Kit.Try("HealTurret prefab", Build);
            SkillOps.Add("healturret", (o, a, b, f1, f2, t) => Place(o, a, b));
        }

        static void Build()
        {
            var bodyPrefab = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiWalkerTurretBody.prefab");
            var masterPrefab = Plugin.Load<GameObject>("RoR2/Base/Engi/EngiWalkerTurretMaster.prefab");
            if (!bodyPrefab || !masterPrefab) { Plugin.Log.LogError("Healing Turret: walker turret prefabs missing."); return; }

            Body = PrefabAPI.InstantiateClone(bodyPrefab, "HealTurretBody", true);
            var b = Body.GetComponent<CharacterBody>();
            LanguageAPI.Add("SKILLPACK_HEALTURRET_NAME", "Healing Turret");
            b.baseNameToken = "SKILLPACK_HEALTURRET_NAME";
            Body.AddComponent<HealTurretHead>();
            Body.AddComponent<HealTurretTethers>();
            ContentAddition.AddBody(Body);

            Master = PrefabAPI.InstantiateClone(masterPrefab, "HealTurretMaster", true);
            Master.GetComponent<CharacterMaster>().bodyPrefab = Body;
            // Keep the mobile turret's follow behaviour but drop its attack drivers.
            int kept = 0;
            foreach (var d in Master.GetComponents<AISkillDriver>())
            {
                if (d.skillSlot != SkillSlot.None) Object.DestroyImmediate(d); else kept++;
            }
            if (kept == 0)
            {
                var f = Master.AddComponent<AISkillDriver>();
                f.customName = "Follow"; f.skillSlot = SkillSlot.None;
                f.moveTargetType = AISkillDriver.TargetType.CurrentLeader;
                f.movementType = AISkillDriver.MovementType.ChaseMoveTarget;
                f.minDistance = 0f; f.maxDistance = float.PositiveInfinity;
                f.aimType = AISkillDriver.AimType.MoveDirection;
                f.shouldSprint = false;
            }
            ContentAddition.AddMaster(Master);
        }

        static void Place(GameObject owner, Vector3 point, Vector3 fwd)
        {
            if (!Master || !owner) return;
            var body = owner.GetComponent<CharacterBody>();
            if (!body) return;
            if (byOwner.TryGetValue(owner, out var old) && old) old.TrueKill();
            var m = new MasterSummon
            {
                masterPrefab = Master,
                position = point + Vector3.up * 0.3f,
                rotation = Quaternion.LookRotation(new Vector3(fwd.x, 0f, fwd.z).sqrMagnitude > 0.01f ? new Vector3(fwd.x, 0f, fwd.z) : Vector3.forward),
                summonerBodyObject = owner,
                ignoreTeamMemberLimit = true,
                inventoryToCopy = body.inventory,
                useAmbientLevel = true
            }.Perform();
            if (m) byOwner[owner] = m;
        }
    }

    public class HealTurretState : KState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "PlaceTurret", "PlaceBubbleShield" }, 0.4f);
            if (isAuthority)
            {
                var ray = GetAimRay();
                Vector3 p = Physics.Raycast(ray, out var h, 30f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore) ? h.point : characterBody.footPosition + ray.direction * 8f;
                if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var g, 20f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p = g.point;
                Op("healturret", p, ray.direction);
            }
        }
        public override void FixedUpdate() { base.FixedUpdate(); if (isAuthority && fixedAge >= 0.4f) outer.SetNextStateToMain(); }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    // Forces the turret's aim straight up every frame so the head stays locked upward whatever the AI wants.
    public class HealTurretHead : MonoBehaviour
    {
        InputBankTest bank;
        void Awake() { bank = GetComponent<InputBankTest>(); }
        void ForceUp()
        {
            if (!bank) bank = GetComponent<InputBankTest>();
            if (bank) bank.aimDirection = Vector3.up;
        }
        void FixedUpdate() { ForceUp(); }
        void Update() { ForceUp(); }
        void LateUpdate() { ForceUp(); }
    }

    // Heals (server) and draws tethers (everywhere) to the nearest allies in range.
    public class HealTurretTethers : MonoBehaviour
    {
        CharacterBody body;
        readonly List<CharacterBody> targets = new List<CharacterBody>();
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        Material mat;
        float scan;

        void Awake()
        {
            body = GetComponent<CharacterBody>();
            mat = Plugin.Load<Material>("RoR2/Base/Common/VFX/matHealBeam.mat") ?? Plugin.Load<Material>("RoR2/Base/Common/VFX/matHealBeam2.mat");
        }

        Vector3 Head() => body.corePosition + Vector3.up * 1.4f;

        void FixedUpdate()
        {
            if (!body) return;
            scan -= Time.fixedDeltaTime;
            if (scan <= 0f) { scan = 0.2f; Rescan(); }
            if (!UnityEngine.Networking.NetworkServer.active) return;
            foreach (var t in targets)
            {
                if (!t || !t.healthComponent || !t.healthComponent.alive) continue;
                float rate = HealingTurretKit.HealPerSec * (t.master && body.master && t.master == body.master.minionOwnership.ownerMaster ? HealingTurretKit.OwnerBonus : 1f);
                t.healthComponent.Heal(t.healthComponent.fullCombinedHealth * rate * Time.fixedDeltaTime, default(ProcChainMask));
            }
        }

        void Rescan()
        {
            targets.Clear();
            var team = body.teamComponent ? body.teamComponent.teamIndex : TeamIndex.None;
            var cand = new List<(float d, CharacterBody b)>();
            foreach (var tc in TeamComponent.GetTeamMembers(team))
            {
                var cb = tc ? tc.body : null;
                if (!cb || cb == body || !cb.healthComponent || !cb.healthComponent.alive) continue;
                if (cb.GetComponent<HealTurretHead>()) continue;   // don't tether other healing turrets
                float d = Vector3.Distance(Head(), cb.corePosition);
                if (d <= HealingTurretKit.Range) cand.Add((d, cb));
            }
            cand.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < cand.Count && i < HealingTurretKit.MaxTethers; i++) targets.Add(cand[i].b);
        }

        LineRenderer Line(int i)
        {
            while (lines.Count <= i)
            {
                var go = new GameObject("HealTether");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 8; lr.widthMultiplier = 0.45f; lr.useWorldSpace = true;
                lr.textureMode = LineTextureMode.Tile; lr.numCapVertices = 2;
                if (mat) lr.material = mat;
                lr.startColor = lr.endColor = new Color(0.6f, 1f, 0.6f, 1f);
                lines.Add(lr);
            }
            return lines[i];
        }

        void LateUpdate()
        {
            if (!body) return;
            for (int i = 0; i < lines.Count; i++) lines[i].enabled = false;
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (!t) continue;
                var lr = Line(i);
                lr.enabled = true;
                Vector3 a = Head(), b = t.corePosition;
                float sag = Mathf.Min(1.5f, Vector3.Distance(a, b) * 0.15f);
                for (int k = 0; k < lr.positionCount; k++)
                {
                    float u = k / (float)(lr.positionCount - 1);
                    lr.SetPosition(k, Vector3.Lerp(a, b, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * sag + Vector3.up * Mathf.Sin(Time.time * 6f + u * 8f) * 0.08f);
                }
                if (lr.material) lr.material.mainTextureOffset = new Vector2(-Time.time * 1.5f, 0f);
            }
        }

        void OnDestroy() { foreach (var l in lines) if (l) Destroy(l.gameObject); }
    }
}
