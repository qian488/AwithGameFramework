using System;
using System.Collections.Generic;
using System.Linq;
using BBads.Application.Configuration;
using BBads.Domain;

namespace BBads.Application.Session
{
    public sealed class BattleCard
    {
        internal BattleCard(int id, BBadsItem item)
        {
            Id = id;
            Item = item;
            CooldownRemaining = item.Cooldown;
        }

        public int Id { get; }
        public BBadsItem Item { get; }
        public BackpackPlacement Placement { get; internal set; }
        public float CooldownRemaining { get; internal set; }
        public float Charge { get; internal set; }
        internal ItemSpawn Scheduled { get; set; }
    }

    public sealed class BBadsBattleBackpack
    {
        public const int Columns = 7;
        public const int Rows = 6;

        private readonly BBadsContent content;
        private readonly BackpackGrid grid;
        private readonly List<BattleCard> cards = new List<BattleCard>();
        private readonly Dictionary<int, BattleCard> placed = new Dictionary<int, BattleCard>();
        private int nextId;

        public BBadsBattleBackpack(BBadsContent content)
        {
            this.content = content;
            var cells = new List<GridCell>();
            for (int y = 1; y <= 3; y++)
                for (int x = 2; x <= 4; x++)
                    cells.Add(new GridCell(x, y));
            grid = new BackpackGrid(Columns, Rows, cells);
            Cards = cards.AsReadOnly();
        }

        public IReadOnlyList<BattleCard> Cards { get; }
        public int Revision { get; private set; }
        public bool HasConnectedCat => cards.Any(card => card.Placement != null && card.Item.Type == BBadsItemType.Fish && AdjacentCats(card).Any());
        public bool IsUnlocked(GridCell cell) => grid.IsCellUnlocked(cell);

        public IReadOnlyList<BattleCard> AdjacentAt(BattleCard card, GridCell anchor)
        {
            BattleCard target = At(anchor);
            int replaced = target != null && target != card ? target.Placement.InstanceId : 0;
            return grid.GetAdjacentItems(content.Footprint(card.Item.Id), anchor, card.Placement?.InstanceId ?? 0, replaced)
                .Select(item => placed[item.InstanceId]).ToArray();
        }

        public BattleCard At(GridCell cell) => grid.TryGetItemAt(cell, out BackpackPlacement item) ? placed[item.InstanceId] : null;

        public BattleCard Add(string itemId, ItemSpawn scheduled = null)
        {
            var card = new BattleCard(++nextId, content.Item(itemId)) { Scheduled = scheduled };
            cards.Add(card);
            Revision++;
            return card;
        }

        public bool CanDrop(BattleCard card, GridCell anchor)
        {
            if (!cards.Contains(card)) return false;
            BackpackItemDefinition definition = content.Footprint(card.Item.Id);
            if (definition.IsSlot) return grid.CanUnlockSlotAt(definition, anchor);
            BattleCard target = At(anchor);
            if (target != null && target != card)
                return card.Placement == null
                    ? grid.CanMergeNew(definition, target.Placement.InstanceId, content.Footprint, out _)
                    : grid.CanMerge(card.Placement.InstanceId, target.Placement.InstanceId, content.Footprint, out _);
            return grid.CanPlace(definition, anchor, card.Placement?.InstanceId ?? 0);
        }

        public bool Drop(BattleCard card, GridCell anchor)
        {
            if (!CanDrop(card, anchor)) return false;

            BackpackItemDefinition definition = content.Footprint(card.Item.Id);
            BattleCard target = At(anchor);
            if (definition.IsSlot)
            {
                grid.TryUnlockSlotAt(definition, anchor, out _);
                cards.Remove(card);
            }
            else if (target != null && target != card)
            {
                BackpackPlacement merged;
                if (card.Placement == null)
                    grid.TryMergeNew(definition, target.Placement.InstanceId, content.Footprint, out merged);
                else
                    grid.TryMerge(card.Placement.InstanceId, target.Placement.InstanceId, content.Footprint, out merged);
                if (card.Placement != null) placed.Remove(card.Placement.InstanceId);
                placed.Remove(target.Placement.InstanceId);
                cards.Remove(card);
                cards.Remove(target);
                Attach(Add(merged.Definition.Id), merged);
            }
            else if (card.Placement != null)
            {
                grid.TryMove(card.Placement.InstanceId, anchor);
            }
            else if (grid.TryPlaceNew(definition, anchor, out BackpackPlacement placement))
            {
                Attach(card, placement);
            }

            card.Scheduled = null;
            Revision++;
            return true;
        }

        public bool ReturnToTray(BattleCard card)
        {
            if (!cards.Contains(card) || card.Placement == null) return false;
            grid.Remove(card.Placement.InstanceId);
            placed.Remove(card.Placement.InstanceId);
            card.Placement = null;
            Revision++;
            return true;
        }

        public bool AutoPlace(BattleCard card)
        {
            for (int y = Rows - 1; y >= 0; y--)
                for (int x = 0; x < Columns; x++)
                    if (Drop(card, new GridCell(x, y))) return true;
            return false;
        }

        public IReadOnlyList<GridCell> Footprint(BattleCard card) => content.Footprint(card.Item.Id).Cells;

        internal void Tick(float delta, float elapsed, float chargeRate, Action<string> summon)
        {
            BattleCard[] scheduled = cards.Where(card => card.Scheduled != null && card.Scheduled.PlaceTime <= elapsed).ToArray();
            foreach (BattleCard card in scheduled)
            {
                ItemSpawn item = card.Scheduled;
                if (item == null) continue;
                Drop(card, new GridCell(item.X, item.Y));
            }

            foreach (BattleCard card in cards)
            {
                if (card.Placement == null || card.Item.Type != BBadsItemType.Fish || card.Item.Cooldown <= 0) continue;
                card.CooldownRemaining -= delta * chargeRate;
                while (card.CooldownRemaining <= 0)
                {
                    card.CooldownRemaining += card.Item.Cooldown;
                    foreach (BattleCard cat in AdjacentCats(card))
                    {
                        var charge = BBadsSummonCharge.Apply(cat.Charge, card.Item.ActivationAmount, cat.Item.FishCost);
                        cat.Charge = charge.Remaining;
                        for (int i = 0; i < charge.Summons; i++) summon(cat.Item.SummonUnitId);
                    }
                }
            }
        }

        private IEnumerable<BattleCard> AdjacentCats(BattleCard card) => grid.GetAdjacentItems(card.Placement)
            .Select(item => placed[item.InstanceId]).Where(item => item.Item.Type == BBadsItemType.Cat);

        private void Attach(BattleCard card, BackpackPlacement placement)
        {
            card.Placement = placement;
            placed.Add(placement.InstanceId, card);
        }
    }
}
