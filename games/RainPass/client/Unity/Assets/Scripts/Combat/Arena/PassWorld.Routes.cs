using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;

namespace Test.Client.Combat
{
    public sealed partial class PassWorld
    {
        private const float CampfireBaseIntensity = 2.4f;
        private const float ShortcutLockedIntensity = 0.65f;
        private const float ShortcutUnlockedIntensity = 3.2f;

        private Light campfireLight;
        private Transform campfireEmberSpire;
        private Light shortcutLanternLight;
        private Material shortcutLanternGlowMaterial;
        private Material shortcutLanternCoreMaterial;
        private bool shortcutUnlockedVisual;

        public void SetShortcutUnlockedVisual(bool unlocked)
        {
            shortcutUnlockedVisual = unlocked;
            if (shortcutLanternGlowMaterial != null)
            {
                shortcutLanternGlowMaterial.color = unlocked
                    ? new Color(1.0f, 0.78f, 0.32f)
                    : new Color(0.28f, 0.30f, 0.34f);
                shortcutLanternGlowMaterial.SetColor("_Glow", unlocked
                    ? new Color(1.65f, 0.85f, 0.20f)
                    : new Color(0.08f, 0.10f, 0.12f));
            }
            if (shortcutLanternCoreMaterial != null)
            {
                shortcutLanternCoreMaterial.color = unlocked
                    ? Color.white
                    : new Color(0.55f, 0.50f, 0.42f);
                shortcutLanternCoreMaterial.SetColor("_Glow", unlocked
                    ? new Color(3.4f, 1.85f, 0.48f)
                    : new Color(0.22f, 0.14f, 0.06f));
            }
            if (shortcutLanternLight != null)
            {
                shortcutLanternLight.color = unlocked
                    ? new Color(1.0f, 0.74f, 0.28f)
                    : new Color(0.75f, 0.62f, 0.45f);
                shortcutLanternLight.intensity = unlocked ? ShortcutUnlockedIntensity : ShortcutLockedIntensity;
                shortcutLanternLight.range = unlocked ? 10.5f : 4.5f;
            }
        }

        internal void AdvanceLandmarks(float time)
        {
            if (campfireLight != null)
            {
                campfireLight.intensity = CampfireBaseIntensity +
                    Mathf.Sin(time * 7.3f) * 0.22f +
                    Mathf.Sin(time * 13.7f) * 0.10f;
            }
            if (campfireEmberSpire != null)
            {
                float flameScaleY = 0.94f + 0.10f * Mathf.Sin(time * 9.1f);
                campfireEmberSpire.localScale = new Vector3(1f, flameScaleY, 1f);
            }
            if (shortcutUnlockedVisual && shortcutLanternLight != null)
            {
                shortcutLanternLight.intensity = ShortcutUnlockedIntensity + 0.25f * Mathf.Sin(time * 3.6f);
            }
        }

        private void ClearLandmarkReferences()
        {
            campfireLight = null;
            campfireEmberSpire = null;
            shortcutLanternLight = null;
            shortcutLanternGlowMaterial = null;
            shortcutLanternCoreMaterial = null;
            shortcutUnlockedVisual = false;
        }

        private void BuildRoute(CombatMap map)
        {
            float depth = map.GateDepth;
            float end = depth + 20;
            var palette = RoutePalette.For(map.Id, map.RegionId);
            var ground = Material("Route floor", palette.Ground, 18, .24f);
            var structure = Material("Route structure", palette.Structure, 15, .34f);
            var highlight = Material("Route trim", palette.Trim, 9, .39f, palette.Glow);
            Box("Route foundation", new Vector3(0, -.35f, (end - 5) / 2), new Vector3(palette.Width * 2 + 3, .7f, end + 5), ground, true);
            Box("Route entrance", new Vector3(0, .9f, -5), new Vector3(palette.Width * 2 + 1, 1.8f, 1), structure, true);
            Box("Route end", new Vector3(0, 1.6f, end), new Vector3(palette.Width * 2 + 1, 3.2f, 1), structure, true);

            foreach (int side in new[] { -1, 1 })
            {
                Box("Route boundary", new Vector3(side * palette.Width, palette.WallHeight / 2, (end - 5) / 2),
                    new Vector3(.72f, palette.WallHeight, end + 5), structure, true);
                if (map.Id == CombatMapId.SaltCauseway)
                    Box("Sea surface", new Vector3(side * (palette.Width + 11), -.48f, end / 2), new Vector3(21.3f, .14f, end + 14), highlight);
                for (int section = 0; section < 12; section++)
                {
                    float z = section * (end + 3) / 12 - 3;
                    if (map.Id == CombatMapId.CedarGrove)
                    {
                        float height = Range(5.2f, 8.4f);
                        var trunk = new Vector3(side * (palette.Width + Range(.65f, 2.2f)), height / 2, z);
                        Shape("Cedar trunk", PrimitiveType.Cylinder, trunk, new Vector3(.56f, height / 2, .56f), structure, geometry);
                        for (int crown = 0; crown < 3; crown++)
                        {
                            var bough = CustomShape("Cedar crown", PassFighterMeshes.CedarBough,
                                trunk + Vector3.up * (height / 2 - 1.55f + crown * 1.15f),
                                new Vector3(2.85f - crown * .58f, 1.85f - crown * .15f, 2.85f - crown * .58f), highlight, geometry);
                            bough.localRotation = Quaternion.Euler(0, crown * 42f + z * 11f, 0);
                        }
                    }
                    else if (map.Id == CombatMapId.SaltCauseway)
                    {
                        Box("Breakwater pier", new Vector3(side * (palette.Width + .4f), .5f, z), new Vector3(1.4f, 3, 1.35f), structure);
                    }
                    else
                    {
                        Box("Foundry rib", new Vector3(side * (palette.Width + .15f), 3.15f, z), new Vector3(.87f, 6.3f, .65f), structure);
                        Box("Furnace light", new Vector3(side * (palette.Width - .41f), 1.58f, z), new Vector3(.12f, .4f, 1.32f), highlight);
                    }
                }
            }

            for (int row = 0; row < 19; row++)
            {
                float z = row * end / 19;
                if (map.Id == CombatMapId.CedarGrove)
                {
                    var slab = Box("Forest step", new Vector3(Mathf.Sin(row * .62f) * .55f, .015f, z), new Vector3(2.05f, .03f, 1.12f), structure);
                    slab.localRotation = Quaternion.Euler(0, Range(-14, 14), 0);
                }
                else
                {
                    float x = map.Id == CombatMapId.EmberFoundry ? 2.95f : 0;
                    Box("Lane seam", new Vector3(x, .014f, z), new Vector3(map.Id == CombatMapId.SaltCauseway ? 6.9f : .18f, .025f, .16f), highlight);
                    if (x > 0) Box("Lane seam", new Vector3(-x, .014f, z), new Vector3(.18f, .025f, .16f), highlight);
                }
            }

            float coverX = map.Id == CombatMapId.SaltCauseway ? 2.75f : 4.6f;
            Cover(-coverX, depth * .31f);
            Cover(coverX, depth * .69f);
            Cover(-coverX, depth + 7.5f);
            Cover(coverX, depth + 13);

            const float opening = 2.15f;
            float wing = palette.Width - opening;
            foreach (int side in new[] { -1, 1 })
            {
                Box("Checkpoint wing", new Vector3(side * (opening + wing / 2), 1.65f, depth), new Vector3(wing + .2f, 3.3f, 1.1f), structure, true);
                Box("Checkpoint beacon", new Vector3(side * (opening + .3f), 2.8f, depth - .59f), new Vector3(.34f, .74f, .16f), highlight);
            }
            Box("Checkpoint beam", new Vector3(0, 3.97f, depth), new Vector3(opening * 2 + 1.4f, .52f, .76f), structure);
            CourtGate = Group("Route checkpoint", Root.transform);
            CourtGate.localPosition = Vector3.forward * depth;
            var collider = CourtGate.gameObject.AddComponent<BoxCollider>();
            collider.center = Vector3.up * 1.95f;
            collider.size = new Vector3(opening * 2 + .12f, 3.9f, .3f);
            for (int bar = -5; bar <= 5; bar++)
                Shape("Checkpoint bar", PrimitiveType.Cube, new Vector3(bar * .41f, 1.92f, 0), new Vector3(.13f, 3.84f, .26f), structure, CourtGate);
            Shape("Checkpoint brace", PrimitiveType.Cube, Vector3.up * 1.82f, new Vector3(opening * 2, .17f, .3f), highlight, CourtGate);

            if (map.RegionId.HasValue)
            {
                BuildRegionLandmarks(map.RegionId.Value, palette, depth, end, structure);
                BuildAdventureLandmarks(palette, depth, structure);
            }

            RefreshLayoutDigest();

            void Cover(float x, float z)
            {
                bool furnace = map.Id == CombatMapId.EmberFoundry;
                float width = furnace ? 1.55f : map.Id == CombatMapId.CedarGrove ? 1.6f : 1.05f;
                var position = new Vector3(x, .97f, z);
                Box(furnace ? "Furnace stack" : "Stone cover", position, new Vector3(width, 1.94f, 1.25f), structure, true);
                Box(furnace ? "Kiln vent" : "Cover cap", position + Vector3.up * 1.02f, new Vector3(width + .2f, .17f, 1.4f), highlight);
            }
        }

        private void BuildRegionLandmarks(AdventureRegionId region, RoutePalette palette, float depth, float end,
            Material structure)
        {
            var brazierFlame = Material("Region landmark glow", Color.white, 0, .35f, palette.LandmarkGlow);
            float edgeX = palette.Width - .55f;
            switch (region)
            {
                case AdventureRegionId.CedarOutskirts:
                    foreach (int side in new[] { -1, 1 })
                    {
                        Box("Watch road milepost", new Vector3(side * (edgeX - .35f), .85f, 4.5f), new Vector3(.34f, 1.7f, .34f), structure);
                        Box("Watchtower frame", new Vector3(side * (palette.Width + 1.2f), 3.6f, depth - 1.5f), new Vector3(1.5f, 7.2f, 1.5f), wood);
                        Box("Watchtower roof", new Vector3(side * (palette.Width + 1.2f), 7.45f, depth - 1.5f), new Vector3(2.4f, .45f, 2.4f), roof);
                    }
                    break;

                case AdventureRegionId.MistwoodBridge:
                    for (int i = 0; i < 6; i++)
                    {
                        float z = 1.5f + i * (end - 3f) / 5f;
                        foreach (int side in new[] { -1, 1 })
                        {
                            Box("Bridge timber post", new Vector3(side * (edgeX - .15f), 1.55f, z), new Vector3(.22f, 3.1f, .22f), wood);
                            Box("Bridge lantern", new Vector3(side * (edgeX - .45f), 2.75f, z), new Vector3(.34f, .46f, .34f), brazierFlame);
                        }
                    }
                    Box("Bridge arch beam", new Vector3(0f, 5.1f, depth * .5f), new Vector3(palette.Width * 2f + .6f, .42f, .55f), wood);
                    break;

                case AdventureRegionId.SaltCauseway:
                    for (int i = 0; i < 5; i++)
                    {
                        float z = 2.0f + i * (end - 4f) / 4f;
                        foreach (int side in new[] { -1, 1 })
                        {
                            Shape("Mooring bollard", PrimitiveType.Cylinder, new Vector3(side * (edgeX - .2f), .45f, z),
                                new Vector3(.46f, .45f, .46f), iron, geometry);
                            Box("Signal pennant pole", new Vector3(side * (palette.Width + .4f), 3.2f, z), new Vector3(.12f, 4.2f, .12f), iron);
                            Box("Signal pennant", new Vector3(side * (palette.Width + .95f), 4.65f, z), new Vector3(1.1f, .52f, .06f), brazierFlame);
                        }
                    }
                    break;

                case AdventureRegionId.TidalBastion:
                    foreach (int side in new[] { -1, 1 })
                    {
                        Box("Bastion bell tower", new Vector3(side * (palette.Width + 1.15f), 4.4f, depth), new Vector3(2.2f, 8.8f, 2.2f), structure);
                        Shape("Warning bell", PrimitiveType.Cylinder, new Vector3(side * (palette.Width + 1.15f), 7.6f, depth),
                            new Vector3(.95f, .55f, .95f), brazierFlame, geometry);
                        Box("Fortress brazier", new Vector3(side * (edgeX - .25f), 1.05f, depth + 5.5f), new Vector3(.65f, 1.2f, .65f), iron);
                        Shape("Brazier fire", PrimitiveType.Sphere, new Vector3(side * (edgeX - .25f), 1.85f, depth + 5.5f),
                            new Vector3(.52f, .52f, .52f), brazierFlame, geometry);
                    }
                    break;

                case AdventureRegionId.EmberFoundry:
                    for (int i = 0; i < 4; i++)
                    {
                        float z = 3.5f + i * (end - 6f) / 3f;
                        foreach (int side in new[] { -1, 1 })
                        {
                            Shape("Slag crucible", PrimitiveType.Cylinder, new Vector3(side * (edgeX - .45f), .68f, z),
                                new Vector3(1.05f, .68f, 1.05f), iron, geometry);
                            Shape("Molten core", PrimitiveType.Cylinder, new Vector3(side * (edgeX - .45f), 1.38f, z),
                                new Vector3(.82f, .06f, .82f), brazierFlame, geometry);
                        }
                    }
                    break;

                case AdventureRegionId.AshSovereignSanctum:
                    for (int i = 0; i < 5; i++)
                    {
                        float z = 2.5f + i * (end - 4f) / 4f;
                        foreach (int side in new[] { -1, 1 })
                        {
                            Box("Obsidian obelisk", new Vector3(side * (edgeX - .3f), 3.4f, z), new Vector3(.78f, 6.8f, .78f), iron);
                            Box("Sovereign rune", new Vector3(side * (edgeX - .72f), 3.6f, z), new Vector3(.10f, 3.8f, .24f), brazierFlame);
                        }
                    }
                    Box("Sanctum crown arch", new Vector3(0f, 6.4f, depth + 11.5f), new Vector3(palette.Width * 1.9f, .65f, .9f), iron);
                    Box("Sanctum ember crest", new Vector3(0f, 6.95f, depth + 11.5f), new Vector3(3.4f, .42f, .42f), brazierFlame);
                    break;
            }
        }

        private void BuildAdventureLandmarks(RoutePalette palette, float depth, Material structure)
        {
            float shrineX = -Mathf.Min(palette.Width - 1.35f, 3.25f);
            Transform shrine = Group("Adventure Campfire Shrine", geometry);
            shrine.localPosition = new Vector3(shrineX, 0f, 0.65f);

            Shape("Campfire hearth", PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f),
                new Vector3(1.12f, 0.04f, 1.12f), iron, shrine);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * (Mathf.PI * 2f / 8f);
                Vector3 stonePos = new Vector3(Mathf.Cos(angle) * 0.62f, 0.13f, Mathf.Sin(angle) * 0.62f);
                Transform ringStone = Shape("Campfire stone", PrimitiveType.Cube, stonePos,
                    new Vector3(0.28f, 0.24f, 0.20f), stone, shrine);
                ringStone.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
            }

            Material charredLog = Material("Campfire charred log", new Color(0.14f, 0.08f, 0.06f), 10, 0.18f,
                new Color(0.24f, 0.05f, 0.01f));
            for (int i = 0; i < 3; i++)
            {
                float yawDeg = i * 120f + 18f;
                Quaternion tilt = Quaternion.Euler(52f, yawDeg, 0f);
                Vector3 offset = tilt * new Vector3(0f, 0f, -0.14f);
                Transform log = Shape("Charred log", PrimitiveType.Cylinder,
                    new Vector3(offset.x, 0.22f, offset.z), new Vector3(0.11f, 0.36f, 0.11f), charredLog, shrine);
                log.localRotation = tilt;
            }

            Material emberGlow = Material("Campfire ember glow", new Color(1f, 0.72f, 0.28f), 0, 0.25f,
                new Color(3.6f, 1.35f, 0.26f));
            Material emberCore = Material("Campfire inner core", new Color(1f, 0.94f, 0.68f), 0, 0.20f,
                new Color(4.5f, 2.4f, 0.62f));
            Shape("Ember bed", PrimitiveType.Sphere, new Vector3(0f, 0.16f, 0f),
                new Vector3(0.54f, 0.20f, 0.54f), emberGlow, shrine);
            campfireEmberSpire = Group("Ember glow spire", shrine);
            campfireEmberSpire.localPosition = new Vector3(0f, 0.18f, 0f);
            CustomShape("Flame outer", PassFighterMeshes.FlameCone, Vector3.zero, new Vector3(0.95f, 0.72f, 0.95f), emberGlow, campfireEmberSpire);
            var innerFlame = CustomShape("Flame inner", PassFighterMeshes.FlameCone, new Vector3(0.03f, 0.04f, -0.02f), new Vector3(0.56f, 0.52f, 0.56f), emberCore, campfireEmberSpire);
            innerFlame.localRotation = Quaternion.Euler(4f, 38f, -5f);
            var sideLick = CustomShape("Flame lick", PassFighterMeshes.FlameCone, new Vector3(-0.08f, 0.02f, 0.05f), new Vector3(0.42f, 0.44f, 0.42f), emberGlow, campfireEmberSpire);
            sideLick.localRotation = Quaternion.Euler(-10f, 110f, 12f);

            Transform lightNode = Group("Campfire light", shrine);
            lightNode.localPosition = new Vector3(0f, 0.96f, 0f);
            campfireLight = lightNode.gameObject.AddComponent<Light>();
            campfireLight.type = LightType.Point;
            campfireLight.color = new Color(1f, 0.56f, 0.18f);
            campfireLight.intensity = CampfireBaseIntensity + 1.1f;
            campfireLight.range = 12.5f;
            campfireLight.renderMode = LightRenderMode.Auto;

            float lanternX = Mathf.Min(palette.Width - 0.9f, 2.75f);
            Transform shortcutLantern = Group("Adventure Shortcut Lantern", geometry);
            shortcutLantern.localPosition = new Vector3(lanternX, 0f, depth - 1.15f);

            shortcutLanternGlowMaterial = Material("Shortcut lantern paper", new Color(0.28f, 0.30f, 0.34f), 8, 0.34f,
                new Color(0.08f, 0.10f, 0.12f));
            shortcutLanternCoreMaterial = Material("Shortcut lantern core", new Color(0.55f, 0.50f, 0.42f), 0, 0.30f,
                new Color(0.22f, 0.14f, 0.06f));
            Shape("Shortcut plinth", PrimitiveType.Cube, new Vector3(0f, 0.18f, 0f),
                new Vector3(0.56f, 0.36f, 0.56f), structure, shortcutLantern);
            Shape("Shortcut post", PrimitiveType.Cube, new Vector3(0f, 1.24f, 0f),
                new Vector3(0.14f, 1.92f, 0.14f), iron, shortcutLantern);
            Shape("Shortcut roof", PrimitiveType.Cube, new Vector3(0f, 2.48f, 0f),
                new Vector3(0.54f, 0.14f, 0.54f), iron, shortcutLantern);
            Shape("Shortcut glow housing", PrimitiveType.Cube, new Vector3(0f, 2.20f, 0f),
                new Vector3(0.36f, 0.44f, 0.36f), shortcutLanternGlowMaterial, shortcutLantern);
            Shape("Shortcut glow core", PrimitiveType.Sphere, new Vector3(0f, 2.20f, 0f),
                new Vector3(0.22f, 0.28f, 0.22f), shortcutLanternCoreMaterial, shortcutLantern);

            Transform lanternLightNode = Group("Shortcut lantern light", shortcutLantern);
            lanternLightNode.localPosition = new Vector3(0f, 2.20f, 0f);
            shortcutLanternLight = lanternLightNode.gameObject.AddComponent<Light>();
            shortcutLanternLight.type = LightType.Point;
            shortcutLanternLight.renderMode = LightRenderMode.Auto;
            SetShortcutUnlockedVisual(false);
        }

        internal readonly struct RoutePalette
        {
            private RoutePalette(float width, float wallHeight, Color ground, Color structure, Color trim, Color glow,
                Color sky, Color key, float fogDensity, Color landmarkGlow)
            {
                Width = width;
                WallHeight = wallHeight;
                Ground = ground;
                Structure = structure;
                Trim = trim;
                Glow = glow;
                Sky = sky;
                Key = key;
                FogDensity = fogDensity;
                LandmarkGlow = landmarkGlow;
            }

            internal readonly float Width, WallHeight, FogDensity;
            internal readonly Color Ground, Structure, Trim, Glow, Sky, Key, LandmarkGlow;

            internal static RoutePalette For(CombatMapId map, AdventureRegionId? region = null)
            {
                if (region.HasValue)
                {
                    switch (region.Value)
                    {
                        case AdventureRegionId.CedarOutskirts:
                            return new RoutePalette(8.2f, 1.12f,
                                new Color(.16f, .23f, .16f), new Color(.29f, .23f, .16f), new Color(.31f, .48f, .19f), Color.black,
                                new Color(.24f, .37f, .31f), new Color(.84f, .98f, .76f), .026f, new Color(1.8f, 1.15f, .42f));
                        case AdventureRegionId.MistwoodBridge:
                            return new RoutePalette(8.2f, 1.12f,
                                new Color(.13f, .19f, .20f), new Color(.22f, .18f, .16f), new Color(.22f, .40f, .36f), new Color(.06f, .14f, .12f),
                                new Color(.14f, .24f, .30f), new Color(.68f, .84f, .96f), .034f, new Color(2.6f, 1.25f, .34f));
                        case AdventureRegionId.SaltCauseway:
                            return new RoutePalette(4.45f, .95f,
                                new Color(.52f, .51f, .45f), new Color(.61f, .65f, .64f), new Color(.17f, .38f, .44f), Color.black,
                                new Color(.52f, .68f, .76f), new Color(.90f, .97f, 1f), .016f, new Color(.55f, 1.55f, 2.0f));
                        case AdventureRegionId.TidalBastion:
                            return new RoutePalette(4.45f, .95f,
                                new Color(.31f, .35f, .39f), new Color(.36f, .41f, .47f), new Color(.18f, .32f, .48f), new Color(.04f, .09f, .16f),
                                new Color(.21f, .29f, .39f), new Color(.68f, .80f, .96f), .023f, new Color(2.4f, 1.35f, .42f));
                        case AdventureRegionId.EmberFoundry:
                            return new RoutePalette(10.4f, 5.15f,
                                new Color(.23f, .18f, .16f), new Color(.26f, .19f, .18f), new Color(.79f, .28f, .105f), new Color(.9f, .13f, .02f),
                                new Color(.27f, .15f, .12f), new Color(1f, .68f, .38f), .020f, new Color(2.8f, .95f, .22f));
                        case AdventureRegionId.AshSovereignSanctum:
                            return new RoutePalette(10.4f, 5.15f,
                                new Color(.17f, .13f, .14f), new Color(.19f, .14f, .16f), new Color(.86f, .22f, .16f), new Color(1.25f, .18f, .06f),
                                new Color(.20f, .09f, .10f), new Color(1f, .52f, .32f), .024f, new Color(3.4f, .55f, .16f));
                    }
                }

                if (map == CombatMapId.CedarGrove) return new RoutePalette(8.2f, 1.12f,
                    new Color(.16f, .23f, .16f), new Color(.29f, .23f, .16f), new Color(.31f, .48f, .19f), Color.black,
                    new Color(.27f, .40f, .34f), new Color(.82f, .97f, .72f), .031f, new Color(2.2f, 1.0f, .3f));
                if (map == CombatMapId.SaltCauseway) return new RoutePalette(4.45f, .95f,
                    new Color(.52f, .51f, .45f), new Color(.61f, .65f, .64f), new Color(.17f, .38f, .44f), Color.black,
                    new Color(.52f, .68f, .76f), new Color(.89f, .96f, 1f), .018f, new Color(.5f, 1.4f, 1.9f));
                return new RoutePalette(10.4f, 5.15f,
                    new Color(.23f, .18f, .16f), new Color(.26f, .19f, .18f), new Color(.79f, .28f, .105f), new Color(.9f, .13f, .02f),
                    new Color(.27f, .15f, .12f), new Color(1f, .68f, .38f), .018f, new Color(2.8f, .95f, .22f));
            }
        }
    }
}
