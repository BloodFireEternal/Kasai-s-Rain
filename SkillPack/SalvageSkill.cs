using EntityStates;
using RoR2;
using RoR2.Skills;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SkillPack
{
    // Engineer secondary alt "ReWire": hack a broken drone or turret (the ones that sit around stages) with a progress bar,
    // turning it into a free, temporary turret that does not count towards the turret limit and slowly breaks down.
    public static class ReWireKit
    {
        public const float HackTime = 5f, Range = 15f, Lifetime = 30f;

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Engi/EngiBody.prefab", "secondary", "EngiReWire", "ReWire",
                "Aim at a <style=cIsUtility>broken drone or turret</style> and <style=cIsUtility>hold</style> to hack it with a progress bar; you must <style=cIsUtility>stay near it</style>. " +
                "It comes back to life for <style=cIsUtility>30s</style> without counting towards your turret limit, then <style=cIsHealth>shuts off</style> and needs money or another hack. Hacks take 30s to recharge.",
                typeof(ReWireState), 30f, "RoR2/Base/Captain/CallSupplyDropHacking.asset", "Weapon", false, true);
            SkillOps.Add("salvage", (o, a, b, f1, f2, t) => Complete(o, a));
        }

        public static bool IsBroken(PurchaseInteraction p) => p && p.available && p.gameObject.name.Contains("Broken") && p.GetComponent<SummonMasterBehavior>();

        static void Complete(GameObject owner, Vector3 pos)
        {
            PurchaseInteraction best = null; float bd = 6f;
            foreach (var p in InstanceTracker.GetInstancesList<PurchaseInteraction>())
            {
                if (!IsBroken(p)) continue;
                float d = Vector3.Distance(p.transform.position, pos);
                if (d < bd) { bd = d; best = p; }
            }
            if (!best) return;
            var smb = best.GetComponent<SummonMasterBehavior>();
            var prefab = smb ? smb.masterPrefab : null;
            Vector3 at = best.transform.position + Vector3.up * 0.6f;
            if (!prefab) return;
            string brokenName = best.gameObject.name.Replace("(Clone)", "").Trim();
            Quaternion brokenRot = best.transform.rotation;
            Kit.Fx("RoR2/Base/Drones/BrokenDroneVFX.prefab", at, 1.5f);
            NetworkServer.Destroy(best.gameObject);
            var master = new MasterSummon
            {
                masterPrefab = prefab, position = at, rotation = Quaternion.identity, summonerBodyObject = owner,
                ignoreTeamMemberLimit = true      // and it is never registered as a deployable, so it never counts towards the turret cap
            }.Perform();
            if (master) Plugin.Instance.StartCoroutine(ShutOff(master, brokenName, at, brokenRot));
        }

        // After 30s the unit shuts off and becomes a broken drone/turret again: it needs money or another hack.
        static IEnumerator ShutOff(CharacterMaster master, string brokenName, Vector3 at, Quaternion rot)
        {
            float t = 0f;
            while (t < Lifetime && master && master.GetBody() != null) { t += 0.5f; yield return new WaitForSeconds(0.5f); }
            if (!master) yield break;
            var body = master.GetBody();
            if (body) at = body.footPosition + Vector3.up * 0.2f;
            if (body) master.TrueKill();
            var brokenPrefab = Plugin.Load<GameObject>("RoR2/Base/Drones/" + brokenName + ".prefab");
            if (brokenPrefab)
            {
                var go = Object.Instantiate(brokenPrefab, at, rot);
                NetworkServer.Spawn(go);
                Kit.Fx("RoR2/Base/Drones/BrokenDroneVFX.prefab", at, 1.2f);
            }
            else Plugin.Log.LogWarning("ReWire: no broken prefab named " + brokenName);
        }
    }

    // A billboarded progress bar floating over the thing being hacked.
    public class WorldHackBar : MonoBehaviour
    {
        public Transform target; public float fraction;
        LineRenderer bg, fill;

        void Awake()
        {
            var src = Plugin.Load<Material>("RoR2/DLC1/MajorAndMinorConstruct/matMajorConstructBeam.mat");
            LineRenderer Mk(string n, Color c, float w)
            {
                var g = new GameObject(n); g.transform.SetParent(transform, false);
                var l = g.AddComponent<LineRenderer>();
                l.positionCount = 2; l.useWorldSpace = true; l.widthMultiplier = w; l.numCapVertices = 2;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (src) { var m = new Material(src); foreach (var p in new[] { "_TintColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, c); l.sharedMaterial = m; }
                l.startColor = l.endColor = c;
                return l;
            }
            bg = Mk("bg", new Color(0.05f, 0.05f, 0.05f, 0.9f), 0.34f);
            fill = Mk("fill", new Color(0.75f, 0.85f, 1f, 1f), 0.22f);
        }

        void LateUpdate()
        {
            if (!target) { Destroy(gameObject); return; }
            var cam = Camera.main;
            Vector3 right = cam ? cam.transform.right : Vector3.right;
            Vector3 c = target.position + Vector3.up * 3f;
            Vector3 l = c - right * 1.4f, r = c + right * 1.4f;
            bg.SetPosition(0, l); bg.SetPosition(1, r);
            fill.SetPosition(0, l); fill.SetPosition(1, Vector3.Lerp(l, r, Mathf.Clamp01(fraction)));
            fill.enabled = fraction > 0.01f;
        }
    }

    public class ReWireState : KState
    {
        PurchaseInteraction target; WorldHackBar bar; float progress; bool done;
        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(0.5f, false);
            if (!isAuthority) return;
            var ray = GetAimRay();
            float bestAngle = 20f;
            foreach (var p in InstanceTracker.GetInstancesList<PurchaseInteraction>())
            {
                if (!ReWireKit.IsBroken(p)) continue;
                Vector3 to = p.transform.position - ray.origin;
                if (to.magnitude > ReWireKit.Range) continue;
                float a = Vector3.Angle(ray.direction, to);
                if (a < bestAngle) { bestAngle = a; target = p; }
            }
            if (!target) { Fail(); return; }
            var go = new GameObject("ReWireBar");
            bar = go.AddComponent<WorldHackBar>(); bar.target = target.transform;
            TryPlay(new[] { "Gesture, Override" }, new[] { "PlaceTurret" }, 0.4f);
        }

        void Fail()
        {
            done = true;
            if (activatorSkillSlot) activatorSkillSlot.AddOneStock();   // nothing was salvaged, no cooldown spent
            outer.SetNextStateToMain();
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority || done) return;
            StartAimMode(0.3f, false);
            if (!target || !target.available || !inputBank.skill2.down ||
                Vector3.Distance(target.transform.position, characterBody.corePosition) > ReWireKit.Range) { Fail(); return; }
            progress += Time.fixedDeltaTime;
            if (bar) bar.fraction = progress / ReWireKit.HackTime;
            if (progress >= ReWireKit.HackTime)
            {
                done = true;
                Op("salvage", target.transform.position, Vector3.zero);
                outer.SetNextStateToMain();
            }
        }

        public override void OnExit()
        {
            if (bar) Destroy(bar.gameObject);
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }
}
