using System;
using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// Which clutter each map type gets, beyond the dead trees: civilisation props (ClutterProps) and landscape
    /// (ClutterLand). Rates are spots per 1000 open tiles on Ruins / Valleys / Mesas. near: 0 anywhere, 1 beside
    /// ruins, 2 out in the open.
    /// </summary>
    public static class ClutterCatalog
    {
        public delegate void AreaAdd(string name, float ruins, float valleys, float mesas, float radiusMin, float radiusMax, float densityMin, float densityMax,
                                     Func<Transform, float, float, int, Transform> build, int near);
        public delegate void SingleAdd(string name, float ruins, float valleys, float mesas, float footprint, Func<Transform, int, Transform> build, int near);
        public delegate void LineAdd(string name, float ruins, float valleys, float mesas, float lengthMin, float lengthMax, float width,
                                     Func<Transform, float, int, Transform> build, int near);

        public static void Register(AreaAdd area, SingleAdd single, LineAdd line)
        {
            const int Any = 0, Ruins = 1, Open = 2;
            // Civilisation left behind: thickest round the ruined city, thinner out in the valleys and on the mesas.
            // (Cars and school buses are scrap deposits now - wrecks scavengers strip, which block like any wreck - not clutter.
            // The giant skeleton, leaking barrels and waste puddles were dropped.)
            //                                   ruins  valleys mesas
            line("Power poles",                   0.8f, 0.6f,  0.5f, 24f, 52f, 1.2f, ClutterProps.PoleLine, Open);
            single("Highway sign",                0.6f, 0.3f,  0.2f, 1.9f, ClutterProps.HighwaySign, Any);
            single("Billboard",                   0.4f, 0.15f, 0.1f, 2.8f, ClutterProps.Billboard, Ruins);
            single("Fallout shelter sign",        0.4f, 0.1f,  0.1f, 1.2f, ClutterProps.FalloutShelterSign, Ruins);
            single("Radiation sign",              0.5f, 0.4f,  0.6f, 0.5f, ClutterProps.RadiationSign, Any);
            single("Keep out board",              0.5f, 0.3f,  0.3f, 0.8f, ClutterProps.KeepOutBoard, Any);
            area("Junk pile",                     1.0f, 0.4f,  0.4f, 1.5f, 3f, 0f, 0f, (p, r, d, s) => ClutterProps.JunkPile(p, r, s), Ruins);
            single("Tyre stack",                  0.6f, 0.3f,  0.2f, 0.9f, ClutterProps.TyreStack, Any);
            single("Oil drums",                   0.8f, 0.4f,  0.4f, 1.1f, ClutterProps.DrumGroup, Any);
            single("Dead fridge",                 0.4f, 0.15f, 0.1f, 0.95f, ClutterProps.DeadFridge, Ruins);
            single("Shopping trolley",            0.5f, 0.1f,  0.1f, 0.6f, ClutterProps.ShoppingTrolley, Ruins);
            line("Barbed-wire fence",             0.6f, 0.8f,  0.5f, 14f, 34f, 0.9f, ClutterProps.FenceRun, Open);
            // Rubble and the burnt shadows.
            area("Concrete rubble",               2.0f, 0.4f,  0.5f, 2f, 4f, 0f, 0f, (p, r, d, s) => ClutterProps.ConcreteRubble(p, r, s), Ruins);
            single("Burnt-shadow wall",           0.5f, 0.15f, 0.1f, 1.8f, ClutterProps.FlashShadowWall, Ruins);
            RegisterLand(area, single, line);
        }

        /// <summary>Landscape clutter (rocks, craters, ash, bones...), added when ClutterLand arrives.</summary>
        static void RegisterLand(AreaAdd area, SingleAdd single, LineAdd line)
        {
            const int Any = 0, Open = 2;
            //                                   ruins  valleys mesas
            area("Rocks",                         0.8f, 2.5f,  3.5f, 2f, 5f, 0.3f, 0.9f, ClutterLand.RockCluster, Any);
            single("Boulder",                     0.5f, 1.5f,  2.5f, 1.5f, (p, s) => ClutterLand.Rock(p, (s & 0x7fffffff) % ClutterLand.RockVariants, s), Any);
            area("Crater",                        0.6f, 0.5f,  1.2f, 2f, 6f, 0f, 0f, (p, r, d, s) => ClutterLand.Crater(p, r, s), Open);
            area("Ash drift",                     1.0f, 1.0f,  1.5f, 2f, 5f, 0f, 0f, (p, r, d, s) => ClutterLand.AshDrift(p, r, s), Any);
            area("Cracked ground",                0.3f, 0.8f,  0.8f, 3f, 7f, 0f, 0f, (p, r, d, s) => ClutterLand.CrackedGround(p, r, s), Open);
            line("Dry riverbed",                  0.1f, 0.4f,  0.2f, 20f, 45f, 3f, ClutterLand.DryRiverbed, Open);
            area("Fused glass",                   0.4f, 0.3f,  0.8f, 1f, 3f, 0f, 0f, (p, r, d, s) => ClutterLand.FusedGlass(p, r, s), Open);
            single("Bones",                       0.3f, 1.0f,  0.7f, 1.4f, ClutterLand.BonePile, Any);
            area("Dead scrub",                    1.0f, 3.0f,  2.0f, 2f, 4f, 0.3f, 1f, ClutterLand.ScrubPatch, Any);
            // Tumbleweeds roll with the same wind as the drifting ash (wind is given in the spot's own turned frame).
            single("Tumbleweed",                  0.5f, 1.5f,  1.0f, 0.6f,
                   (p, s) => ClutterLand.Tumbleweed(p, s, p.InverseTransformDirection(WastelandAtmosphere.WindFor(MapSeed)), 6f), Open);
        }

        /// <summary>The seed of the map being decorated (set by ClutterView before it builds).</summary>
        public static int MapSeed;
    }

    /// <summary>The sky and air (drifting ash, dust devils, the glow on the horizon), made once per map.</summary>
    public static class WastelandAtmosphereHook
    {
        public static GameObject Create(Transform parent, float mapWidth, float mapHeight, int seed) =>
            WastelandAtmosphere.Create(parent, mapWidth, mapHeight, seed).gameObject;
    }
}
