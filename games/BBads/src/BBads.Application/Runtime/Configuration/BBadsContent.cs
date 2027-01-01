using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BBads.Domain;

namespace BBads.Application.Configuration
{
    public sealed class BBadsContent
    {
        private readonly Dictionary<string, BBadsItem> items;
        private readonly Dictionary<string, BBadsUnit> units;
        private readonly Dictionary<string, BBadsAttackProfile> attacks;
        private readonly Dictionary<string, BackpackItemDefinition> footprints;

        private BBadsContent(BBadsConfiguration config, Dictionary<string, List<GridCell>> shapes)
        {
            Scenario = config.GetScenario("demo_001");
            items = config.Items.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            units = config.Units.ToDictionary(unit => unit.Id, StringComparer.OrdinalIgnoreCase);
            attacks = config.AttackProfiles.ToDictionary(attack => attack.Id, StringComparer.OrdinalIgnoreCase);
            footprints = new Dictionary<string, BackpackItemDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (BBadsItem item in config.Items)
            {
                if (!shapes.TryGetValue(item.ShapeResourcePath, out List<GridCell> cells))
                    throw new InvalidDataException($"Unknown shape '{item.ShapeResourcePath}' for item '{item.Id}'.");
                footprints.Add(item.Id, new BackpackItemDefinition(item.Id, cells,
                    item.Type == BBadsItemType.Slot, item.MergeGroup, item.MergeLevel, item.NextItemId));
            }
        }

        public BBadsScenario Scenario { get; }

        public static BBadsContent Load() => new BBadsContent(BBadsConfiguration.Load(Read), ReadShapes());

        public BBadsItem Item(string id) => items[id];
        public BBadsUnit Unit(string id) => units[id];
        public BBadsAttackProfile Attack(string id) => attacks[id];
        public BackpackItemDefinition Footprint(string id) => footprints[id];

        public static string ResolveShopItem(BBadsOwnedItem item)
        {
            int level = Math.Clamp(item.EvolutionTier, 1, 4);
            int boosted = Math.Clamp(item.EvolutionTier + 1, 1, 4);
            return item.ItemId.ToLowerInvariant() switch
            {
                "fish_tide" => "Fish" + level,
                "fish_koi" or "abyss_leviathan" => "Fish" + boosted,
                "cat_stray" => "CatStray" + level,
                "cat_gangster" => "CatGangster" + level,
                "alchemist_sovereign" => "CatGangster" + boosted,
                "cat_baseball" or "iron_crate" => "CatBaseball" + level,
                "aegis_bell" or "citadel_bulkhead" => "CatBaseball" + boosted,
                "cat_grenade" or "venom_flask" => "CatGrenade" + level,
                "plague_vial" => "CatGrenade" + boosted,
                "cat_rocket" => "CatRocket" + level,
                "tempest_admiral" => "CatRocket" + boosted,
                _ => item.ItemId
            };
        }

        private static string Read(string name)
        {
            using Stream stream = typeof(BBadsContent).Assembly.GetManifestResourceStream($"BBads.Content.{name}.csv");
            if (stream == null)
                throw new InvalidDataException($"Missing BBads table '{name}'.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static Dictionary<string, List<GridCell>> ReadShapes()
        {
            var shapes = new Dictionary<string, List<GridCell>>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StringReader(Read("shapes"));
            if (reader.ReadLine() != "shape,x,y")
                throw new InvalidDataException("The shapes table requires shape,x,y headers.");
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] fields = line.Split(',');
                if (fields.Length != 3 || string.IsNullOrWhiteSpace(fields[0]) ||
                    !int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ||
                    !int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                    throw new InvalidDataException($"Invalid cell in shapes table: {line}");
                if (!shapes.TryGetValue(fields[0], out List<GridCell> cells))
                {
                    cells = new List<GridCell>();
                    shapes.Add(fields[0], cells);
                }
                cells.Add(new GridCell(x, y));
            }
            return shapes;
        }
    }
}
