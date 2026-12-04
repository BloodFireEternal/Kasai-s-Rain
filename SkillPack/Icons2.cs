using RoR2.Skills;
using System;
using UnityEngine;

namespace SkillPack
{
    // Icons for the 0.6 skills, built from stock icons. Every generated icon is also written to BepInEx/IconPreview.
    public static class Icons2
    {
        static Sprite Stock(string key)
        {
            var d = Plugin.Load<SkillDef>(key);
            return d ? d.icon : null;
        }

        static void Set(string skill, Sprite s)
        {
            if (!s) { Plugin.Log.LogWarning("No icon built for " + skill); return; }
            if (Kit.Defs.TryGetValue(skill, out var d) && d) d.icon = s;
            IconKit.Dump(skill, s);
        }

        public static void Run()
        {
            Kit.Try("icons", () =>
            {
                var swap = Stock("RoR2/Base/Toolbot/ToolbotBodySwap.asset");
                if (swap)
                {
                    Set("ToolbotOverClock", IconKit.Map(swap, c => IconKit.Symbol(c, 0f)));
                    Set("OperatorSwapProtocol", IconKit.Map2(swap, (u, c) => IconKit.Symbol(c, u < 0.5f ? 0.6f : 0.35f)));
                }
                Set("MercPhantomBody", IconKit.Split(Stock("RoR2/Base/Merc/MercBodyAssaulter.asset"), Stock("RoR2/Base/Merc/MercBodyEvis.asset")));

                var huntressPrimary = Stock("RoR2/Base/Huntress/HuntressBodyFireSeekingArrow.asset");
                var fmj = Stock("RoR2/Base/Commando/CommandoBodyFireFMJ.asset");
                var pistol = Stock("RoR2/Base/Commando/CommandoBodyFirePistol.asset");
                if (huntressPrimary && fmj) Set("HuntressPhotonStar", IconKit.Map(fmj, IconKit.PaletteOf(huntressPrimary)));
                if (huntressPrimary && pistol) Set("CommandoBurst", IconKit.Map(huntressPrimary, IconKit.PaletteOf(pistol)));
                if (fmj) Set("EngiSoundWave", IconKit.Map(fmj, c => IconKit.Hue(c, 0.33f, 1.1f)));

                Func<Color, Color> dirt = c => IconKit.Gradient3(c, new Color(0.22f, 0.14f, 0.08f), new Color(0.45f, 0.25f, 0.55f), new Color(0.75f, 0.75f, 0.72f));
                Set("RexGroundwork", IconKit.Map(Stock("RoR2/Base/Treebot/Skills.Treebot.PlantSonicBoom.asset") ?? Stock("RoR2/Base/Treebot/TreebotBodyPlantSonicBoom.asset"), dirt));
                Set("RexInvasiveIvy", IconKit.Map(Stock("RoR2/Base/Treebot/TreebotBodyFireSyringe.asset"), dirt));
                Set("RexAerialIvy", IconKit.Map(Stock("RoR2/Base/Treebot/TreebotBodySonicBoom.asset"), dirt));

                Set("MageWinterhold", IconKit.Map(Stock("RoR2/Base/Croco/CrocoPassivePoison.asset"),
                    c => IconKit.Gradient3(c, new Color(0.18f, 0.35f, 0.65f), new Color(0.55f, 0.8f, 0.95f), new Color(0.97f, 0.99f, 1f))));

                var desperado = Stock("RoR2/Base/Bandit2/SkullRevolver.asset");
                var smoke = Stock("RoR2/Base/Bandit2/ThrowSmokebomb.asset");
                if (desperado && smoke) Set("BanditEscapist", IconKit.Map(smoke, IconKit.PaletteOf(desperado)));

                if (LaunchPylonSkill.Def != null)
                {
                    var flipped = IconKit.FlipV(Stock("RoR2/Base/Loader/ThrowPylon.asset"));
                    if (flipped) { LaunchPylonSkill.Def.icon = flipped; IconKit.Dump("LoaderLaunchPylon", flipped); }
                }
                Set("EngiReWire", IconKit.Map(Stock("RoR2/Base/Captain/CallSupplyDropHacking.asset"), c => IconKit.Gradient3(c, new Color(0.12f, 0.03f, 0.2f), new Color(0.6f, 0.25f, 0.95f), new Color(0.45f, 1f, 0.35f))));
                Set("CrocoSpew", Stock("RoR2/Base/Croco/CrocoBreath.asset"));
                Set("VoidBoil", IconKit.Map(Stock("RoR2/DLC1/VoidSurvivor/ChargeMegaBlaster.asset"), c => IconKit.Saturate(c, 1.8f)));
                Set("VoidScrape", IconKit.Map(Stock("RoR2/DLC1/VoidSurvivor/VoidBlinkUp.asset"), IconKit.GreyPurple));
                Set("VoidFuel", IconKit.Map(Stock("RoR2/DLC1/VoidSurvivor/CrushCorruption.asset"), IconKit.GreyPurple));
                Set("VoidImplosionPassive", IconKit.Map(Stock("RoR2/DLC1/VoidSurvivor/VoidSurvivorPassive.asset"), IconKit.GreyPurple));
            });
        }
    }
}
