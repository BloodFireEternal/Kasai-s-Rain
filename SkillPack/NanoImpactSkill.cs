using EntityStates;
using R2API;
using RoR2;
using RoR2.Skills;
using System.Collections;
using UnityEngine;

namespace SkillPack
{
    // Artificer utility alt: hold to aim a strike zone, release to call down dark nano-lightning on it. 3 charges.
    public static class NanoImpactKit
    {
        public const float Range = 60f, Radius = 12f;
        public static GameObject StrikeFx;

        public static void Register()
        {
            Kit.Reg("RoR2/Base/Mage/MageBody.prefab", "utility", "MageNanoImpact", "Nano-Impact",
                "<style=cIsUtility>Hold</style> to mark an area. Release to call down <style=cIsDamage>dark lightning</style> across it, striking for <style=cIsDamage>6 x 250% damage</style>. Holds up to <style=cIsUtility>3 charges</style>.",
                typeof(NanoImpactState), 8f, "RoR2/Base/Mage/MageBodyNovaBomb.asset", "Weapon", true, true, 3);
            Kit.Try("Nano strike fx", () =>
            {
                var src = Plugin.Load<GameObject>("RoR2/Base/Lightning/LightningStrikeImpact.prefab");
                if (!src) return;
                StrikeFx = PrefabAPI.InstantiateClone(src, "NanoImpactStrike", false);
                XiColor.RecolorObject(StrikeFx, Dark);
                foreach (var l in StrikeFx.GetComponentsInChildren<Light>(true)) l.color = new Color(0.35f, 0.12f, 0.6f);
                if (StrikeFx.GetComponent<EffectComponent>()) ContentAddition.AddEffect(StrikeFx);
                else { Plugin.Log.LogWarning("Nano strike clone has no EffectComponent, using stock."); StrikeFx = null; }
            });
            SkillOps.Add("nanoimpact", (o, a, b, f1, f2, t) => Plugin.Instance.StartCoroutine(Strike(o, a)));
        }

        // As dark as the Nano Bomb: deep violet, low value.
        public static Color Dark(Color c)
        {
            var o = Color.HSVToRGB(0.74f, 0.85f, 0.38f);
            o.a = c.a;
            return o;
        }

        static IEnumerator Strike(GameObject owner, Vector3 c)
        {
            var body = owner ? owner.GetComponent<CharacterBody>() : null;
            if (!body) yield break;
            for (int i = 0; i < 6; i++)
            {
                Vector2 o = i == 0 ? Vector2.zero : Random.insideUnitCircle * (Radius - 3f);
                Vector3 p = c + new Vector3(o.x, 0f, o.y);
                if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var h, 80f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) p = h.point;
                if (StrikeFx) Kit.FxPrefab(StrikeFx, p, 1.3f); else Kit.Fx("RoR2/Base/Lightning/LightningStrikeImpact.prefab", p, 1.3f);
                Kit.Blast(owner, p, 5f, 2.5f, 400f);
                yield return new WaitForSeconds(0.12f);
            }
        }
    }

    public class NanoImpactState : KState
    {
        GameObject areaPreview;
        Vector3 point;

        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(2f, false);
            if (isAuthority)
            {
                try
                {
                    var tmpl = EntityStateCatalog.InstantiateState(typeof(EntityStates.Treebot.Weapon.AimMortar2)) as EntityStates.AimThrowableBase;
                    var pf = tmpl != null ? tmpl.endpointVisualizerPrefab : null;
                    if (pf) areaPreview = Object.Instantiate(pf);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("Nano-Impact preview: " + e.Message); }
            }
            UpdatePreview();
        }

        void UpdatePreview()
        {
            var ray = GetAimRay();
            int mask = LayerIndex.world.mask;
            point = ray.origin + ray.direction * NanoImpactKit.Range;
            if (Physics.Raycast(ray, out var hit, NanoImpactKit.Range, mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            else if (Physics.Raycast(point + Vector3.up * 5f, Vector3.down, out hit, 60f, mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            if (areaPreview)
            {
                areaPreview.transform.position = point;
                areaPreview.transform.localScale = Vector3.one * NanoImpactKit.Radius;
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            StartAimMode(0.5f, false);
            UpdatePreview();
            if (!inputBank.skill3.down)
            {
                Op("nanoimpact", point, Vector3.zero);
                TryPlay(new[] { "Gesture, Additive", "Gesture, Override" }, new[] { "FireWall", "PrepWall" }, 0.4f);
                outer.SetNextStateToMain();
            }
        }

        public override void OnExit()
        {
            if (areaPreview) Object.Destroy(areaPreview);
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }
}
