using System;
using System.Collections.Generic;
using System.Linq;
using BBads.Application.Configuration;
using BBads.Application.Session;
using BBads.Domain;
using Godot;

public partial class BattleView : Control
{
    private const int CellSize = 35;
    private const int TrayColumns = 4;
    private const int TrayRows = 3;
    private const int TrayPageSize = TrayColumns * TrayRows;

    private static readonly Rect2 Arena = new Rect2(0, 0, 1248, 376);
    private static readonly Rect2 SatchelPanel = new Rect2(0, 386, 476, 256);
    private static readonly Vector2 GridOrigin = new Vector2(115, 422);
    private static readonly Rect2 TrayPanel = new Rect2(488, 386, 760, 256);
    private static readonly Vector2 TrayOrigin = new Vector2(506, 424);
    private static readonly Vector2 TrayItemSize = new Vector2(180, 62);

    private static readonly Color Ink = new Color("f4ecdc");
    private static readonly Color Muted = new Color("b0a69d");
    private static readonly Color Mint = new Color("64e4cf");
    private static readonly Color Gold = new Color("f7c95c");
    private static readonly Color Brass = new Color("c9963d");
    private static readonly Color Crimson = new Color("ec6b65");

    private readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
    private readonly Dictionary<BattleUnit, float> lastUnitHealth = new Dictionary<BattleUnit, float>();
    private readonly Dictionary<BattleUnit, float> hitFlash = new Dictionary<BattleUnit, float>();
    private readonly Dictionary<BattleShot, Vector2> lastShotPos = new Dictionary<BattleShot, Vector2>();
    private readonly List<FloatingDamage> popups = new List<FloatingDamage>();
    private readonly List<ImpactRing> rings = new List<ImpactRing>();

    private BBadsBattle battle;
    private BattleCard dragging;
    private Vector2 cursor;
    private int trayPage;
    private float animTime;
    private string message = "Drag Fish adjacent to Cats inside your leather satchel to surge summons.";

    public event Action<string> Cue;

    public override void _Ready() => MouseExited += () => { dragging = null; QueueRedraw(); };

    public void SetBattle(BBadsBattle value)
    {
        battle = value;
        dragging = null;
        trayPage = 0;
        animTime = 0f;
        lastUnitHealth.Clear();
        hitFlash.Clear();
        lastShotPos.Clear();
        popups.Clear();
        rings.Clear();
        message = "Drag Fish adjacent to Cats inside your leather satchel to surge summons.";
        QueueRedraw();
    }

    public void AdvanceVisuals(float delta)
    {
        animTime += delta;
        if (battle == null) return;

        var alive = new HashSet<BattleUnit>(battle.Units);
        foreach (BattleUnit unit in battle.Units)
        {
            if (lastUnitHealth.TryGetValue(unit, out float prev) && unit.Health < prev - 0.1f)
            {
                float dmg = prev - unit.Health;
                hitFlash[unit] = 0.22f;
                Vector2 pos = ToArena(unit.Position);
                bool friendly = unit.Definition.Camp == BBadsUnitCamp.Player;
                popups.Add(new FloatingDamage(pos + new Vector2((float)(Math.Sin(animTime * 19f) * 10f), -28f), $"-{dmg:0}", friendly ? Crimson : Gold));
                rings.Add(new ImpactRing(pos, friendly ? Crimson : Gold));
            }
            lastUnitHealth[unit] = unit.Health;
        }

        foreach (BattleUnit stale in lastUnitHealth.Keys.Where(u => !alive.Contains(u)).ToList())
        {
            lastUnitHealth.Remove(stale);
            hitFlash.Remove(stale);
        }

        foreach (BattleUnit key in hitFlash.Keys.ToList())
        {
            hitFlash[key] -= delta;
            if (hitFlash[key] <= 0f) hitFlash.Remove(key);
        }

        for (int i = popups.Count - 1; i >= 0; i--)
        {
            popups[i].Age += delta;
            popups[i].Position += new Vector2(0f, -34f * delta);
            if (popups[i].Age >= 0.75f) popups.RemoveAt(i);
        }

        for (int i = rings.Count - 1; i >= 0; i--)
        {
            rings[i].Age += delta;
            if (rings[i].Age >= 0.42f) rings.RemoveAt(i);
        }

        var activeShots = new HashSet<BattleShot>(battle.Shots);
        foreach (BattleShot staleShot in lastShotPos.Keys.Where(s => !activeShots.Contains(s)).ToList())
            lastShotPos.Remove(staleShot);
    }

    internal void DropForSmoke(BattleCard card, GridCell target)
    {
        int index = TrayCards().IndexOf(card);
        if (index < 0) throw new InvalidOperationException("The smoke item must be in the tray.");
        Vector2 source = TrayOrigin + new Vector2(index % TrayColumns * TrayItemSize.X + 24, index / TrayColumns * TrayItemSize.Y + 24);
        using var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = source };
        using var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = CellRect(target).GetCenter() };
        _GuiInput(down);
        _GuiInput(up);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (battle == null) return;
        if (input is InputEventMouseMotion motion)
        {
            cursor = motion.Position;
            QueueRedraw();
        }
        if (input is not InputEventMouseButton mouse) return;
        cursor = mouse.Position;
        if (mouse.Pressed && mouse.ButtonIndex == MouseButton.WheelUp) trayPage = Math.Max(0, trayPage - 1);
        if (mouse.Pressed && mouse.ButtonIndex == MouseButton.WheelDown) trayPage++;
        if (mouse.ButtonIndex != MouseButton.Left) return;

        BBadsBattleBackpack bag = battle.Backpack;
        if (mouse.Pressed)
        {
            dragging = TryCell(cursor, out GridCell cell) ? bag.At(cell) : TrayCard(cursor);
            if (dragging != null)
            {
                message = $"Moving {dragging.Item.DisplayName}...";
                Cue?.Invoke("ui_confirm");
            }
            return;
        }
        if (dragging == null) return;

        if (TryCell(cursor, out GridCell target))
        {
            bool placed = bag.Drop(dragging, target);
            message = !placed ? "That footprint does not fit in those satchel slots." : bag.HasConnectedCat ?
                "Synergy linked! Adjacent Tide Fish surge nearby Cat summoners." : $"Placed {dragging.Item.DisplayName} in satchel.";
            Cue?.Invoke(!placed ? "ui_cancel" : bag.HasConnectedCat ? "synergy_unlock" : "shop_buy");
        }
        else if (TrayPanel.HasPoint(cursor))
        {
            bag.ReturnToTray(dragging);
            message = "Returned item to cargo tray.";
        }
        dragging = null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (battle == null) return;
        DrawArena();
        DrawBag();
        DrawTray();
        if (dragging != null)
            DrawDragGhost();
    }

    private void DrawArena()
    {
        // Full-bleed Kingdom Rush inspired harbor defense battlefield
        Texture2D arenaArt = Texture("res://art/flagship/harbor_arena.png") ?? Texture("res://art/campaign.png");
        if (arenaArt != null)
            DrawTextureRect(arenaArt, Arena, false, Colors.White);
        else
            DrawRect(Arena, new Color("19303c"));

        // Soft top vignette for HUD legibility
        DrawRect(new Rect2(0, 0, Arena.Size.X, 44), new Color(0.06f, 0.08f, 0.12f, 0.62f));
        // Subtle waterline shimmer on the harbor waves
        for (int i = 0; i < 6; i++)
        {
            float sx = 110f + i * 195f + Mathf.Sin(animTime * 1.8f + i) * 18f;
            float sy = 338f + (i % 2) * 12f;
            DrawLine(new Vector2(sx, sy), new Vector2(sx + 54f, sy), new Color(0.76f, 0.94f, 0.98f, 0.28f), 2f);
        }

        // Subtle tactical lane elevation lines on the dock
        for (int i = 0; i < 3; i++)
        {
            float ly = 152f + i * 56f;
            DrawLine(new Vector2(180, ly), new Vector2(1190, ly), new Color(0.95f, 0.88f, 0.72f, 0.14f), 1.5f);
        }

        // Ornate brass frame around arena
        DrawRect(Arena, Brass, false, 2.5f);

        // Top-left Wave Ribbon & Top-right Base Hull Bar
        Text(new Vector2(18, 28), "HARBOR DEFENSE LANE", 18, Gold);
        float progress = battle.Duration > 0 ? battle.Elapsed / battle.Duration : 0f;
        DrawFancyBar(new Vector2(248, 15), 390, 14, progress, Gold, new Color("1c181d"), Brass);
        Text(new Vector2(648, 27), $"{battle.Elapsed:0.0}s / {battle.Duration:0}s", 14, Ink);

        Text(new Vector2(812, 27), $"BASTION {battle.Hull:0}/{battle.MaxHull:0}", 15, Mint);
        DrawFancyBar(new Vector2(970, 15), 258, 14, battle.MaxHull > 0 ? battle.Hull / battle.MaxHull : 0f, Mint, new Color("132126"), Mint.Darkened(0.25f));

        // Fortified Lighthouse Bastion aura on left
        Vector2 home = ToArena(BBadsBattle.BasePosition);
        float pulse = 1f + Mathf.Sin(animTime * 3.2f) * 0.06f;
        DrawCircle(home + new Vector2(0, 18), 32f, new Color(0f, 0f, 0f, 0.35f));
        DrawCircle(home, 26f * pulse, new Color(0.20f, 0.72f, 0.65f, 0.28f));
        DrawArc(home, 29f * pulse, 0, Mathf.Tau, 32, Mint, 2.5f, true);
        DrawArc(home, 21f, 0, Mathf.Tau, 24, Gold, 1.5f, true);
        Text(home + new Vector2(-17, 6), "BASE", 13, Colors.White);

        // Units sorted back-to-front by Y
        foreach (BattleUnit unit in battle.Units.OrderBy(u => u.Position.Y))
            DrawUnit(unit);

        // Glowing projectiles with energy trails
        foreach (BattleShot shot in battle.Shots)
        {
            if (!shot.IsVisible) continue;
            Vector2 center = ToArena(shot.Position);
            Vector2 prev = lastShotPos.TryGetValue(shot, out Vector2 saved) ? saved : center - Vector2.Right * 14f;
            Vector2 dir = (center - prev).LengthSquared() > 0.25f ? (center - prev).Normalized() : Vector2.Right;
            lastShotPos[shot] = center;
            bool friendlyShot = dir.X >= 0f;
            Color trailColor = friendlyShot ? Gold : Crimson;

            DrawLine(center - dir * 24f, center, new Color(trailColor.R, trailColor.G, trailColor.B, 0.24f), 7f);
            DrawLine(center - dir * 14f, center, new Color(trailColor.R, trailColor.G, trailColor.B, 0.70f), 3.5f);
            DrawCircle(center, 10f, new Color(trailColor.R, trailColor.G, trailColor.B, 0.34f));

            Texture2D sprite = ResourceTexture(shot.Profile.ProjectileResourcePath);
            if (sprite != null)
                DrawTextureRect(sprite, new Rect2(center - new Vector2(12, 12), new Vector2(24, 24)), false);
            else
                DrawCircle(center, 5.5f, Colors.White);
        }

        // Expanding impact spark rings
        foreach (ImpactRing ring in rings)
        {
            float t = ring.Age / 0.42f;
            float r = Mathf.Lerp(10f, 38f, t);
            Color c = new Color(ring.Color.R, ring.Color.G, ring.Color.B, (1f - t) * 0.85f);
            DrawArc(ring.Position, r, 0, Mathf.Tau, 24, c, 2.5f * (1f - t * 0.5f), true);
        }

        // Floating damage numbers
        foreach (FloatingDamage popup in popups)
        {
            float alpha = Mathf.Clamp(1f - popup.Age / 0.75f, 0f, 1f);
            DrawString(ThemeDB.FallbackFont, popup.Position + new Vector2(1.5f, 1.5f), popup.Text, HorizontalAlignment.Center, -1, 17, new Color(0, 0, 0, alpha * 0.85f));
            DrawString(ThemeDB.FallbackFont, popup.Position, popup.Text, HorizontalAlignment.Center, -1, 17, new Color(popup.Color.R, popup.Color.G, popup.Color.B, alpha));
        }
    }

    private void DrawUnit(BattleUnit unit)
    {
        Vector2 basePos = ToArena(unit.Position);
        bool friendly = unit.Definition.Camp == BBadsUnitCamp.Player;
        Color faction = friendly ? Mint : Crimson;
        float radius = unit.IsBoss ? 34f : 24f;
        float bob = Mathf.Sin(animTime * 6.5f + unit.GetHashCode() * 0.13f) * 2.5f;
        Vector2 center = basePos + new Vector2(0, bob);

        // Ground elliptical shadow for 2.5D depth
        DrawSetTransform(basePos + new Vector2(0, radius * 0.78f), 0f, new Vector2(1.15f, 0.42f));
        DrawCircle(Vector2.Zero, radius * 0.95f, new Color(0f, 0f, 0f, 0.42f));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        // Boss radiant aura
        if (unit.IsBoss)
            DrawArc(center, radius + 8f, 0, Mathf.Tau, 32, Gold, 3f, true);

        // Medallion backdrop + rim
        bool flashing = hitFlash.ContainsKey(unit);
        DrawCircle(center, radius + 3f, flashing ? Colors.White : faction.Darkened(0.62f));
        DrawArc(center, radius + 3f, 0, Mathf.Tau, 28, flashing ? Colors.White : (unit.IsBoss ? Gold : faction), 2.5f, true);

        Texture2D sprite = ResourceTexture(unit.Definition.PictureResourcePath);
        if (sprite == null && !string.IsNullOrEmpty(unit.Definition.SpineResourcePath))
            sprite = Texture($"res://art/portraits/{unit.Definition.SpineResourcePath}.png");

        if (sprite != null)
        {
            Color tint = flashing ? new Color(1.5f, 1.5f, 1.5f, 1f) : Colors.White;
            DrawTextureRect(sprite, new Rect2(center - new Vector2(radius, radius), new Vector2(radius * 2, radius * 2)), false, tint);
        }
        else
        {
            Text(center + new Vector2(-7, 6), unit.IsBoss ? "★" : unit.Definition.DisplayName.Substring(0, 1), 18, Colors.White);
        }

        // Crisp bordered health bar above unit
        float hpW = radius * 2.1f;
        DrawFancyBar(center + new Vector2(-hpW * 0.5f, -radius - 12f), hpW, 6f, unit.MaxHealth > 0 ? unit.Health / unit.MaxHealth : 0f,
            friendly ? new Color("53e8a4") : new Color("f05b5b"), new Color(0.08f, 0.06f, 0.09f, 0.9f), new Color(0, 0, 0, 0.75f));
    }

    private void DrawBag()
    {
        // Stitched leather satchel panel backdrop
        Texture2D bagBg = Texture("res://art/flagship/leather_bag_panel.png");
        if (bagBg != null)
            DrawTextureRect(bagBg, SatchelPanel, false, new Color(0.92f, 0.88f, 0.84f, 1f));
        else
            DrawRect(SatchelPanel, new Color("2a1d17"));
        DrawRect(SatchelPanel, Brass, false, 2f);

        // Header badge inside leather satchel
        DrawRect(new Rect2(SatchelPanel.Position.X + 12, SatchelPanel.Position.Y + 6, 452, 24), new Color(0.10f, 0.07f, 0.06f, 0.82f));
        Text(new Vector2(SatchelPanel.Position.X + 20, SatchelPanel.Position.Y + 23), "TACTICAL SATCHEL  (7×6)", 14, Gold);
        if (battle.Backpack.HasConnectedCat)
            Text(new Vector2(SatchelPanel.Position.X + 324, SatchelPanel.Position.Y + 23), "⚡ TIDE LINKED", 13, Mint);

        BBadsBattleBackpack bag = battle.Backpack;
        for (int y = 0; y < BBadsBattleBackpack.Rows; y++)
            for (int x = 0; x < BBadsBattleBackpack.Columns; x++)
            {
                var cell = new GridCell(x, y);
                Rect2 rect = CellRect(cell);
                bool unlocked = bag.IsUnlocked(cell);
                DrawRect(rect, unlocked ? new Color(0.16f, 0.12f, 0.10f, 0.82f) : new Color(0.07f, 0.05f, 0.05f, 0.74f));
                DrawRect(rect, unlocked ? new Color("9e7a52") : new Color("47362b"), false, unlocked ? 1.5f : 1f);
            }

        // Draw placed cards
        foreach (BattleCard card in bag.Cards)
        {
            if (card.Placement == null) continue;
            bool isFish = card.Item.Type == BBadsItemType.Fish;
            Color accent = isFish ? Mint : Gold;
            foreach (GridCell offset in bag.Footprint(card))
            {
                GridCell anchor = card.Placement.Anchor;
                Rect2 cellRect = CellRect(new GridCell(anchor.X + offset.X, anchor.Y + offset.Y)).Grow(-2);
                DrawRect(cellRect, accent.Darkened(0.66f));
                DrawRect(cellRect, accent, false, 1.5f);
            }
            Rect2 origin = CellRect(card.Placement.Anchor);
            DrawIcon(card, origin.Grow(-3));
            float fill = isFish && card.Item.Cooldown > 0
                ? 1f - card.CooldownRemaining / card.Item.Cooldown
                : card.Item.FishCost > 0 ? card.Charge / card.Item.FishCost : 0f;
            DrawFancyBar(origin.Position + new Vector2(2, CellSize - 7), CellSize - 6, 4f, fill, accent, new Color(0.08f, 0.07f, 0.09f), Colors.Black);
        }

        // Animated golden charge arcs connecting adjacent Fish -> Cat pairs!
        foreach (BattleCard card in bag.Cards)
        {
            if (card.Placement == null || card.Item.Type != BBadsItemType.Fish) continue;
            Vector2 from = CellRect(card.Placement.Anchor).GetCenter();
            foreach (BattleCard neighbor in bag.AdjacentAt(card, card.Placement.Anchor))
            {
                if (neighbor.Item.Type != BBadsItemType.Cat || neighbor.Placement == null) continue;
                Vector2 to = CellRect(neighbor.Placement.Anchor).GetCenter();
                float glow = 0.55f + 0.45f * Mathf.Sin(animTime * 6f);
                DrawLine(from, to, new Color(Gold.R, Gold.G, Gold.B, 0.28f * glow), 7f);
                DrawLine(from, to, new Color(Mint.R, Mint.G, Mint.B, 0.90f), 2.5f);
                Vector2 spark = from.Lerp(to, (animTime * 1.4f) % 1f);
                DrawCircle(spark, 4.5f, Gold);
            }
        }

        // Drag target footprint preview
        if (dragging != null && TryCell(cursor, out GridCell target))
        {
            bool valid = bag.CanDrop(dragging, target);
            Color tint = valid ? Mint : Crimson;
            foreach (GridCell offset in bag.Footprint(dragging))
                DrawRect(CellRect(new GridCell(target.X + offset.X, target.Y + offset.Y)).Grow(-2), tint, false, 3f);
            if (valid && (dragging.Item.Type == BBadsItemType.Fish || dragging.Item.Type == BBadsItemType.Cat))
            {
                BBadsItemType opposite = dragging.Item.Type == BBadsItemType.Fish ? BBadsItemType.Cat : BBadsItemType.Fish;
                foreach (BattleCard neighbor in bag.AdjacentAt(dragging, target))
                    if (neighbor.Item.Type == opposite && neighbor.Placement != null)
                        DrawLine(CellRect(target).GetCenter(), CellRect(neighbor.Placement.Anchor).GetCenter(), Gold, 3f);
            }
        }
    }

    private void DrawTray()
    {
        DrawRect(TrayPanel, new Color(0.10f, 0.08f, 0.13f, 0.94f));
        DrawRect(TrayPanel, Brass, false, 2f);
        Text(new Vector2(TrayPanel.Position.X + 16, TrayPanel.Position.Y + 25), "CARGO TRAY  ·  DRAG INTO SATCHEL", 15, Gold);
        Text(new Vector2(TrayPanel.Position.X + 16, TrayPanel.Position.Y + TrayPanel.Size.Y - 12), message, 13, battle.Backpack.HasConnectedCat ? Mint : Muted);

        List<BattleCard> cards = TrayCards();
        if (cards.Count == 0)
        {
            Text(TrayOrigin + new Vector2(8, 36), "All cargo deployed. New crates arrive during waves.", 15, Muted);
            return;
        }
        int pageSize = Math.Min(TrayPageSize, cards.Count - trayPage * TrayPageSize);
        for (int i = 0; i < pageSize; i++)
        {
            BattleCard card = cards[trayPage * TrayPageSize + i];
            bool isFish = card.Item.Type == BBadsItemType.Fish;
            Color accent = isFish ? Mint : Gold;
            Rect2 rect = new Rect2(TrayOrigin + new Vector2(i % TrayColumns * TrayItemSize.X, i / TrayColumns * TrayItemSize.Y), TrayItemSize).Grow(-4);
            DrawRect(rect, new Color("1b1623"));
            DrawRect(rect, accent.Darkened(0.25f), false, 1.5f);

            Rect2 iconSlot = new Rect2(rect.Position + new Vector2(6, 7), new Vector2(40, 40));
            DrawRect(iconSlot, new Color("100d15"));
            DrawIcon(card, iconSlot.Grow(-2));

            Text(rect.Position + new Vector2(54, 24), card.Item.DisplayName, 13, Ink);
            Text(rect.Position + new Vector2(54, 43), $"{(isFish ? "Tide" : "Summon")} · Lv.{card.Item.MergeLevel}", 12, accent);
        }
        if (cards.Count > TrayPageSize)
            Text(new Vector2(TrayPanel.Position.X + TrayPanel.Size.X - 180, TrayPanel.Position.Y + 25), $"Page {trayPage + 1}/{(cards.Count + TrayPageSize - 1) / TrayPageSize}", 13, Muted);
    }

    private void DrawDragGhost()
    {
        Rect2 ghost = new Rect2(cursor - new Vector2(24, 24), new Vector2(48, 48));
        DrawRect(ghost, new Color(0.12f, 0.10f, 0.16f, 0.85f));
        DrawRect(ghost, Gold, false, 2f);
        DrawIcon(dragging, ghost.Grow(-4));
    }

    private void DrawIcon(BattleCard card, Rect2 rect)
    {
        Texture2D sprite = ResourceTexture(card.Item.PictureResourcePath);
        if (sprite != null) DrawTextureRect(sprite, rect, false);
        else Text(rect.Position + new Vector2(10, 24), "+", 18, Gold);
    }

    private void Text(Vector2 position, string value, int size, Color color) =>
        DrawString(ThemeDB.FallbackFont, position, value, HorizontalAlignment.Left, -1, size, color);

    private void DrawFancyBar(Vector2 position, float width, float height, float value, Color fill, Color bg, Color border)
    {
        var rect = new Rect2(position, new Vector2(width, height));
        DrawRect(rect, bg);
        float fillW = width * Mathf.Clamp(value, 0f, 1f);
        if (fillW > 0.5f)
        {
            DrawRect(new Rect2(position, new Vector2(fillW, height)), fill);
            DrawRect(new Rect2(position, new Vector2(fillW, Math.Max(1.5f, height * 0.35f))), fill.Lightened(0.28f));
        }
        DrawRect(rect, border, false, 1f);
    }

    private List<BattleCard> TrayCards()
    {
        var cards = battle.Backpack.Cards.Where(card => card.Placement == null).ToList();
        trayPage = Math.Clamp(trayPage, 0, Math.Max(0, (cards.Count - 1) / TrayPageSize));
        return cards;
    }

    private BattleCard TrayCard(Vector2 position)
    {
        if (!new Rect2(TrayOrigin, new Vector2(TrayItemSize.X * TrayColumns, TrayItemSize.Y * TrayRows)).HasPoint(position)) return null;
        List<BattleCard> cards = TrayCards();
        Vector2 local = position - TrayOrigin;
        int index = trayPage * TrayPageSize + (int)(local.Y / TrayItemSize.Y) * TrayColumns + (int)(local.X / TrayItemSize.X);
        return index < cards.Count ? cards[index] : null;
    }

    private static bool TryCell(Vector2 position, out GridCell cell)
    {
        Vector2 local = position - GridOrigin;
        cell = new GridCell((int)(local.X / CellSize), BBadsBattleBackpack.Rows - 1 - (int)(local.Y / CellSize));
        return new Rect2(GridOrigin, new Vector2(CellSize * BBadsBattleBackpack.Columns, CellSize * BBadsBattleBackpack.Rows)).HasPoint(position);
    }

    private static Rect2 CellRect(GridCell cell) => new Rect2(GridOrigin + new Vector2(cell.X, BBadsBattleBackpack.Rows - 1 - cell.Y) * CellSize, new Vector2(CellSize - 2, CellSize - 2));

    private static Vector2 ToArena(System.Numerics.Vector2 position) => new Vector2(616f + position.X * 185f, 224f - position.Y * 68f);

    private Texture2D ResourceTexture(string key) => string.IsNullOrEmpty(key) ? null : Texture("res://art/" + (key.StartsWith("BBads/", StringComparison.Ordinal) ? key.Substring(6) : key) + ".png");

    private Texture2D Texture(string path)
    {
        if (!textures.TryGetValue(path, out Texture2D texture))
        {
            texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
            textures.Add(path, texture);
        }
        return texture;
    }

    private sealed class FloatingDamage
    {
        public FloatingDamage(Vector2 position, string text, Color color)
        {
            Position = position;
            Text = text;
            Color = color;
        }

        public Vector2 Position;
        public string Text;
        public Color Color;
        public float Age;
    }

    private sealed class ImpactRing
    {
        public ImpactRing(Vector2 position, Color color)
        {
            Position = position;
            Color = color;
        }

        public Vector2 Position;
        public Color Color;
        public float Age;
    }
}
