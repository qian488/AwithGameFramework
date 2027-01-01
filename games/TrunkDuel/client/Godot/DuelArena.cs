using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

internal sealed partial class DuelArena : Control
{
    private static readonly Color Background = new("#0d1218");
    private static readonly Color Friendly = new("#5ce6a8");
    private static readonly Color Enemy = new("#f07c65");
    private static readonly Color Gold = new("#f4cf6e");
    private static readonly Color Bronze = new("#8c6d3b");
    private static readonly Color Cyan = new("#66e0f0");
    private static readonly string[] LegacyPortraits =
    {
        "", "dawnwatch_paladin", "dawnwatch_archer", "stormspire_mage",
        "ironroot_warden", "stormspire_voltknight", "voidlantern_stalker"
    };

    private readonly Dictionary<int, Texture2D> portraits = new();
    private readonly Dictionary<int, Vector2> priorFighterPositions = new();
    private readonly List<CombatFx> activeFx = new();
    private DuelRules rules;
    private BoardFrame match;
    private int seat;
    private int selected = -1;
    private int held = -1;
    private int hovered = -1;
    private bool moved;
    private bool canPrepare;
    private Vector2 pointer;
    private Vector2 press;
    private float sinceTick;
    private float animTime;
    private string themeKey;
    private Color backgroundTint = Background;
    private Color panelTint = new Color(0.08f, 0.17f, 0.18f, 0.72f);
    private Color accentTint = Gold;

    private sealed record BoardFrame(DuelPhase Phase, int Round, int FightTick, IReadOnlyList<DuelSeatSnapshot> Seats,
        IReadOnlyList<DuelFighterSnapshot> Fighters, IReadOnlyList<DuelCombatEvent> LastTickEvents);

    private sealed class CombatFx
    {
        public Vector2 From;
        public Vector2 To;
        public string Label;
        public Color Color;
        public bool IsSkill;
        public bool IsCrit;
        public float Age;
    }

    private int OwnBoard => match.Seats.Count == 3 ? 1 - seat : 0;

    internal event Action<int> Selected;
    internal event Action<int> Scouted;
    internal event Action<int, int> Moved;

    internal void ShowMatch(DuelRules layout, DuelSnapshot value, int playerSeat, bool interactive, int selection)
        => Present(layout, new BoardFrame(value.Phase, value.Round, value.FightTick, value.Seats, value.Fighters, value.LastTickEvents),
            playerSeat, interactive, selection);

    internal void ShowCoop(DuelRules layout, CoopGuardSnapshot value, int playerSeat, bool interactive, int selection)
        => Present(layout, new BoardFrame(value.Phase switch
        {
            CoopGuardPhase.Waiting => DuelPhase.WaitingForOpponent,
            CoopGuardPhase.Preparing => DuelPhase.Preparing,
            CoopGuardPhase.Fighting => DuelPhase.Fighting,
            _ => DuelPhase.Finished
        }, value.Wave, value.FightTick, value.Seats, value.Fighters, Array.Empty<DuelCombatEvent>()),
            playerSeat, interactive, selection);

    internal void UseTheme(string key)
    {
        if (key == themeKey) return;
        themeKey = key;
        backgroundTint = Background;
        panelTint = new Color(0.08f, 0.17f, 0.18f, 0.72f);
        accentTint = Gold;
        if (key == null) return;
        using var theme = JsonDocument.Parse(FileAccess.GetFileAsString($"res://Resources/{key}.json"));
        backgroundTint = new Color(theme.RootElement.GetProperty("Background").GetString());
        Color rawPanel = new Color(theme.RootElement.GetProperty("Panel").GetString());
        panelTint = new Color(rawPanel.R, rawPanel.G, rawPanel.B, 0.74f);
        accentTint = new Color(theme.RootElement.GetProperty("Accent").GetString());
    }

    private void Present(DuelRules layout, BoardFrame value, int playerSeat, bool interactive, int selection)
    {
        bool tickAdvanced = match?.FightTick != value.FightTick || match.Phase != value.Phase || match.Round != value.Round;
        if (tickAdvanced)
        {
            sinceTick = 0;
            priorFighterPositions.Clear();
            if (match?.Phase == DuelPhase.Fighting && match.Round == value.Round)
                foreach (var fighter in match.Fighters)
                    priorFighterPositions[fighter.Id] = new Vector2(fighter.X, fighter.Y);
            if (match?.Phase != value.Phase || match?.Round != value.Round)
                activeFx.Clear();
        }
        if (!interactive || rules != layout || match?.Round != value.Round)
        {
            held = hovered = -1;
            moved = false;
        }
        rules = layout;
        match = value;
        seat = playerSeat;
        canPrepare = interactive;
        selected = selection;

        if (tickAdvanced && value.LastTickEvents.Count > 0 && rules != null)
            SpawnCombatFx(value);

        QueueRedraw();
    }

    private void SpawnCombatFx(BoardFrame frame)
    {
        var (origin, side) = Geometry();
        var centers = new Dictionary<int, Vector2>();
        foreach (var fighter in frame.Fighters)
        {
            float column = seat == 0 || frame.Seats.Count == 3 ? fighter.X : rules.Columns * 2 - 1 - fighter.X;
            var point = origin + new Vector2(side * (column + 0.42f * (int)(column / rules.Columns)), fighter.Y * side);
            centers[fighter.Id] = point + new Vector2(side * 0.5f, side * 0.5f);
        }
        foreach (var hit in frame.LastTickEvents)
        {
            if (!centers.TryGetValue(hit.AttackerId, out var from) || !centers.TryGetValue(hit.TargetId, out var to))
                continue;
            Color ink = hit.IsCrit ? Gold : hit.IsSkill ? Cyan : Enemy;
            string txt = hit.IsCrit ? $"CRIT -{hit.Damage}!" : hit.IsSkill ? $"⚡ -{hit.Damage}" : $"-{hit.Damage}";
            activeFx.Add(new CombatFx { From = from, To = to, Label = txt, Color = ink, IsSkill = hit.IsSkill, IsCrit = hit.IsCrit, Age = 0f });
        }
        while (activeFx.Count > 24) activeFx.RemoveAt(0);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        animTime += dt;
        bool dirty = false;
        if (match?.Phase == DuelPhase.Fighting && sinceTick < 0.28f)
        {
            sinceTick += dt;
            dirty = true;
        }
        for (int i = activeFx.Count - 1; i >= 0; i--)
        {
            activeFx[i].Age += dt;
            if (activeFx[i].Age > 0.55f) activeFx.RemoveAt(i);
            dirty = true;
        }
        if (dirty || match?.Phase == DuelPhase.Preparing)
            QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (!canPrepare || match == null) return;
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            pointer = button.Position;
            if (button.Pressed)
            {
                held = SlotAt(pointer, OwnBoard);
                hovered = held;
                press = pointer;
                moved = false;
                if (held < 0 && match.Seats.Count == 2 && SlotAt(pointer, 1) is int rival && rival >= 0) Scouted?.Invoke(rival);
            }
            else
            {
                int target = SlotAt(pointer, OwnBoard);
                int source = held;
                held = hovered = -1;
                if (source >= 0 && moved && target >= 0 && target != source) Moved?.Invoke(source, target);
                else if (source >= 0 && !moved) Selected?.Invoke(source);
                moved = false;
            }
            AcceptEvent();
            QueueRedraw();
        }
        else if (input is InputEventMouseMotion motion && held >= 0)
        {
            pointer = motion.Position;
            moved |= pointer.DistanceSquaredTo(press) > 25;
            hovered = SlotAt(pointer, OwnBoard);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var fullRect = new Rect2(Vector2.Zero, Size);
        DrawRect(fullRect, backgroundTint);

        // Full-bleed TFT / Golden Spatula carved stone & bronze arena backdrop
        Texture2D arenaBg = TrunkDuelTheme.LoadTexture("res://Resources/Art/Generated/flagship_arena_bg.png");
        if (arenaBg != null)
        {
            Color modulate = string.IsNullOrEmpty(themeKey) ? new Color(0.95f, 0.96f, 0.98f, 1f) : backgroundTint.Lightened(0.45f);
            DrawTextureRect(arenaBg, fullRect, false, modulate);
            DrawRect(fullRect, new Color(0.04f, 0.06f, 0.10f, 0.28f));
        }

        // Gilded bronze outer arena border
        DrawRect(fullRect.Grow(-1), Bronze, false, 2.5f);
        DrawRect(fullRect.Grow(-4), new Color(Gold.R, Gold.G, Gold.B, 0.35f), false, 1f);

        if (match == null || rules == null) return;
        var (origin, side) = Geometry();
        var ownPieces = match.Seats[seat].Cells;
        var preview = held < 0 || hovered < 0
            ? Array.Empty<int>()
            : DuelBoard.PreviewMerge(rules, ownPieces, held, hovered);
        bool fighting = match.Phase is DuelPhase.Fighting or DuelPhase.RoundResult or DuelPhase.Finished && match.Fighters.Count > 0;

        // Glowing golden clash divider between boards
        if (match.Seats.Count >= 2)
        {
            float dividerX = origin.X + (rules.Columns + 0.21f) * side;
            float topY = origin.Y + 4f;
            float botY = origin.Y + rules.Rows * side - 8f;
            float midY = (topY + botY) * 0.5f;
            DrawLine(new Vector2(dividerX, topY), new Vector2(dividerX, botY), new Color(Gold.R, Gold.G, Gold.B, 0.25f), 6f);
            DrawLine(new Vector2(dividerX, topY), new Vector2(dividerX, botY), new Color(Gold.R, Gold.G, Gold.B, 0.78f), 2f);
            var diamond = new[]
            {
                new Vector2(dividerX, midY - 12f), new Vector2(dividerX + 9f, midY),
                new Vector2(dividerX, midY + 12f), new Vector2(dividerX - 9f, midY)
            };
            DrawColoredPolygon(diamond, new Color(0.12f, 0.10f, 0.08f, 0.92f));
            DrawPolyline(new[] { diamond[0], diamond[1], diamond[2], diamond[3], diamond[0] }, Gold, 2f, true);
        }

        for (int board = 0; board < match.Seats.Count; board++)
        {
            int boardSeat = match.Seats.Count == 3 ? board < 2 ? 1 - board : 2 : board == 0 ? seat : 1 - seat;
            bool own = boardSeat == seat;
            bool enemy = board == match.Seats.Count - 1;
            var start = origin + new Vector2(board * (rules.Columns + 0.42f) * side, 0);
            var frame = enemy ? Enemy : Friendly;

            // Ornate header pill above each formation
            var pill = new Rect2(start + new Vector2(0, -30), new Vector2(rules.Columns * side - 6, 24));
            DrawRect(pill, new Color(0.06f, 0.08f, 0.12f, 0.84f));
            DrawRect(pill, frame.Darkened(0.25f), false, 1.5f);
            string title = own ? "✦ YOUR FORMATION" : enemy ? "⚔ RIVAL FORMATION" : "✦ ALLY FORMATION";
            Caption(pill.Position + new Vector2(10, 17), title, 14, frame);

            var pieces = match.Seats[boardSeat].Cells;
            for (int slot = 0; slot < pieces.Count; slot++)
            {
                var point = start + new Vector2(slot % rules.Columns, slot / rules.Columns) * side;
                var cell = new Rect2(point, new Vector2(side - 6, side - 6));

                // Translucent obsidian/jade/ember tactical stone tile
                Color tileBg = enemy ? new Color(0.22f, 0.11f, 0.10f, 0.72f) : panelTint;
                Color tileRim = enemy ? new Color(0.76f, 0.42f, 0.34f, 0.55f) : new Color(0.42f, 0.76f, 0.66f, 0.52f);
                DrawRect(cell, tileBg);
                DrawRect(cell, tileRim, false, 1.5f);
                DrawRect(cell.Grow(-3), new Color(1f, 1f, 1f, 0.06f), false, 1f);

                if (own && (slot == selected || slot == held || slot == hovered && held != hovered))
                {
                    DrawRect(cell, accentTint, false, 3f);
                    DrawRect(cell.Grow(-2), new Color(accentTint.R, accentTint.G, accentTint.B, 0.16f));
                }
                if (own && Contains(preview, slot))
                {
                    float pulse = 0.65f + 0.35f * Mathf.Sin(animTime * 7f);
                    DrawRect(cell.Grow(-2), new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f * pulse));
                    DrawRect(cell.Grow(-2), Cyan, false, 3f);
                }
                if (!fighting && pieces[slot] is DuelPiece piece)
                    DrawHero(cell, piece.HeroId, piece.Stars, piece.Level, frame);
            }
        }

        if (fighting) DrawFight(origin, side);

        if (held >= 0 && moved && ownPieces[held] is DuelPiece dragged)
        {
            var ghost = new Rect2(pointer - new Vector2(side * 0.38f, side * 0.38f), new Vector2(side * 0.80f, side * 0.80f));
            DrawRect(ghost.Grow(2), new Color(0, 0, 0, 0.65f));
            DrawHero(ghost, dragged.HeroId, dragged.Stars, dragged.Level, Gold);
        }
    }

    private void DrawFight(Vector2 origin, float side)
    {
        float blend = Math.Min(1f, sinceTick * DuelSession.TicksPerSecond);
        foreach (var fighter in match.Fighters)
        {
            if (fighter.Health <= 0) continue;
            var current = new Vector2(fighter.X, fighter.Y);
            if (priorFighterPositions.TryGetValue(fighter.Id, out var prior))
                current = prior.Lerp(current, blend);
            float column = seat == 0 || match.Seats.Count == 3 ? current.X : rules.Columns * 2 - 1 - current.X;
            var point = origin + new Vector2(side * (column + 0.42f * (int)(column / rules.Columns)), current.Y * side);
            float bob = Mathf.Sin(animTime * 7f + fighter.Id * 1.7f) * 2.0f;
            var tile = new Rect2(point + new Vector2(6, 4 + bob), new Vector2(side - 18, side - 18));
            var frame = fighter.Seat == seat || match.Seats.Count == 3 && fighter.Seat != 2 ? Friendly : Enemy;

            // Ground shadow
            DrawRect(new Rect2(point.X + 10, point.Y + side - 16, side - 26, 7), new Color(0f, 0f, 0f, 0.45f));
            DrawHero(tile, fighter.HeroId, fighter.Stars, 0, frame);

            // Crisp beveled health bar
            var bar = new Rect2(tile.Position + new Vector2(2, tile.Size.Y + 2), new Vector2(tile.Size.X - 4, 7));
            DrawRect(bar, new Color(0.06f, 0.08f, 0.11f, 0.92f));
            float pct = Mathf.Clamp((float)fighter.Health / Math.Max(1, fighter.MaxHealth), 0f, 1f);
            var fillRect = new Rect2(bar.Position, new Vector2(bar.Size.X * pct, bar.Size.Y));
            DrawRect(fillRect, frame);
            DrawRect(new Rect2(fillRect.Position, new Vector2(fillRect.Size.X, 2f)), frame.Lightened(0.32f));
            DrawRect(bar, new Color(0, 0, 0, 0.85f), false, 1f);
        }

        // Render smooth persistent combat beams, shockwave rings, and floating damage popups
        foreach (var fx in activeFx)
        {
            float t = Mathf.Clamp(fx.Age / 0.55f, 0f, 1f);
            float alpha = 1f - t;
            if (fx.Age < 0.30f)
            {
                float beamAlpha = 1f - fx.Age / 0.30f;
                DrawLine(fx.From, fx.To, new Color(fx.Color.R, fx.Color.G, fx.Color.B, beamAlpha * 0.32f), fx.IsSkill ? 11f : 6f, true);
                DrawLine(fx.From, fx.To, new Color(fx.Color.R, fx.Color.G, fx.Color.B, beamAlpha * 0.92f), fx.IsSkill ? 4.5f : 2.5f, true);
                Vector2 orb = fx.From.Lerp(fx.To, Math.Min(1f, fx.Age / 0.18f));
                DrawCircle(orb, fx.IsSkill ? 7f : 4.5f, Colors.White);
            }
            if (fx.IsSkill || fx.IsCrit)
            {
                float radius = Mathf.Lerp(10f, 44f, t);
                DrawArc(fx.To, radius, 0, Mathf.Tau, 24, new Color(fx.Color.R, fx.Color.G, fx.Color.B, alpha * 0.85f), 2.5f, true);
            }
            Vector2 labelPos = fx.To + new Vector2(-18f, -14f - t * 44f);
            DrawString(ThemeDB.FallbackFont, labelPos + new Vector2(1.5f, 1.5f), fx.Label, HorizontalAlignment.Left, -1, fx.IsCrit ? 19 : 16, new Color(0, 0, 0, alpha * 0.9f));
            DrawString(ThemeDB.FallbackFont, labelPos, fx.Label, HorizontalAlignment.Left, -1, fx.IsCrit ? 19 : 16, new Color(fx.Color.R, fx.Color.G, fx.Color.B, alpha));
        }
    }

    private void DrawHero(Rect2 slot, int heroId, int stars, int level, Color frame)
    {
        var portrait = Portrait(heroId);
        Color starRim = TrunkDuelTheme.StarBorderColor(stars);
        var card = slot.Grow(-3);

        // Card base & faction glow
        DrawRect(card, new Color(0.06f, 0.08f, 0.12f, 0.94f));
        var art = new Rect2(card.Position + new Vector2(2, 2), new Vector2(card.Size.X - 4, card.Size.Y - 19));
        if (portrait != null) DrawTextureRect(portrait, art, false);

        // Metallic star-tier outer border + faction inner highlight
        DrawRect(card, starRim, false, stars >= 2 ? 2.5f : 1.8f);
        DrawRect(art, new Color(frame.R, frame.G, frame.B, 0.65f), false, 1f);

        // Bottom star nameplate bar
        var footer = new Rect2(card.Position.X + 1, card.End.Y - 17, card.Size.X - 2, 16);
        DrawRect(footer, new Color(0.05f, 0.07f, 0.10f, 0.92f));
        string starText = new string('★', Math.Max(1, stars));
        Caption(footer.Position + new Vector2(5, 13), starText, 12, starRim);

        // Top-right Lv badge when buffed by merge constellations
        if (level > 1)
        {
            var lvPill = new Rect2(card.End.X - 34, card.Position.Y + 3, 31, 15);
            DrawRect(lvPill, new Color(0.14f, 0.11f, 0.05f, 0.92f));
            DrawRect(lvPill, Gold, false, 1f);
            Caption(lvPill.Position + new Vector2(4, 12), $"L{level}", 11, Gold);
        }
    }

    internal Texture2D Portrait(int heroId)
    {
        if (portraits.TryGetValue(heroId, out var texture)) return texture;
        string key = TrunkDuelExtendedCatalog.TryGetHero(heroId, out var hero)
            ? hero.PortraitResourceKey
            : heroId > 0 && heroId < LegacyPortraits.Length ? "Art/Generated/Heroes/" + LegacyPortraits[heroId] : null;
        texture = key == null ? null : TrunkDuelTheme.LoadTexture($"res://Resources/{key}.png");
        portraits.Add(heroId, texture);
        return texture;
    }

    private void Caption(Vector2 point, string value, int size, Color tint) =>
        DrawString(ThemeDB.FallbackFont, point, value, HorizontalAlignment.Left, -1, size, tint);

    private (Vector2 Origin, float Side) Geometry()
    {
        float columns = rules.Columns * match.Seats.Count + 0.42f * (match.Seats.Count - 1);
        float side = Math.Max(20, Math.Min((Size.X - 44) / columns, (Size.Y - 62) / rules.Rows));
        return (new Vector2((Size.X - side * columns) / 2, 42), side);
    }

    internal Vector2 CenterOf(int slot)
    {
        var (origin, side) = Geometry();
        return origin + new Vector2(OwnBoard * (rules.Columns + 0.42f) + slot % rules.Columns + 0.5f, slot / rules.Columns + 0.5f) * side;
    }

    private int SlotAt(Vector2 point, int board)
    {
        var (origin, side) = Geometry();
        point -= origin + new Vector2(board * (rules.Columns + 0.42f) * side, 0);
        if (point.X < 0 || point.Y < 0 || point.X >= rules.Columns * side || point.Y >= rules.Rows * side)
            return -1;
        return (int)(point.Y / side) * rules.Columns + (int)(point.X / side);
    }

    private static bool Contains(IReadOnlyList<int> values, int value)
    {
        foreach (int item in values)
            if (item == value) return true;
        return false;
    }
}
